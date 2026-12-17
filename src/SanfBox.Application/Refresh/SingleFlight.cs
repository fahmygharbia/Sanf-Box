namespace SanfBox.Application.Refresh;

/// <summary>
/// One refresh per source at a time, with everybody who asked for it while it runs sharing the one answer.
///
/// Without this, two people opening the same supplier at the same moment pay for the same pull twice, and a page that
/// retries on a slow answer pays a third time. The first caller does the work; the others wait for its result, including
/// its failure - a refresh that failed is an answer, and repeating it immediately would only spend again.
/// </summary>
/// <summary>
/// One refresh's answer, and whether this caller is the one that performed it. The flag exists because the work is not
/// only the fetch: whoever performed the read is the one that stores it and records its failure, and a caller that joined
/// an in-flight read must do neither - it would write the same row twice and could record a failure after the reading was
/// already stored.
/// </summary>
public sealed record FlightOutcome<T>(T Value, bool Performed);

public sealed class SingleFlight
{
    private readonly Dictionary<string, Task<object?>> _running = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>How many refreshes are in flight. Used by tests and by the screen that shows what is running.</summary>
    public int Running
    {
        get
        {
            lock (_gate)
            {
                return _running.Count;
            }
        }
    }

    /// <summary>
    /// The result of the refresh for this key: either this caller's own work or the work already running. The key is
    /// registered before the work starts, so a work that finishes instantly cannot leave the key behind as a stale
    /// completed task, and it is free again as soon as the work settles - successfully or not.
    /// </summary>
    public Task<FlightOutcome<T>> RunAsync<T>(string key, Func<Task<T>> work)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(work);

        Task<object?> shared;
        TaskCompletionSource<object?>? start = null;

        lock (_gate)
        {
            if (!_running.TryGetValue(key, out shared!))
            {
                start = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
                shared = start.Task;
                _running[key] = shared;
            }
        }

        // Started outside the lock: the work itself may take seconds, and it may call back into this object.
        if (start is not null)
        {
            _ = CompleteAsync(key, work, start);
        }

        return Unwrap<T>(shared, start is not null);
    }

    private async Task CompleteAsync<T>(string key, Func<Task<T>> work, TaskCompletionSource<object?> completion)
    {
        object? result = null;
        Exception? failure = null;

        try
        {
            result = await work().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // The failure is the answer every waiter gets; it is not remembered beyond them.
            failure = error;
        }

        // The key is freed before the waiters are woken. The other order leaves a window where a waiter resumes, asks
        // again and is handed the answer it has just finished with instead of starting the work it asked for.
        lock (_gate)
        {
            _running.Remove(key);
        }

        if (failure is null)
        {
            completion.SetResult(result);
        }
        else
        {
            completion.SetException(failure);
        }
    }

    private static async Task<FlightOutcome<T>> Unwrap<T>(Task<object?> shared, bool performed)
    {
        var value = await shared.ConfigureAwait(false);
        return new FlightOutcome<T>((T)value!, performed);
    }
}
