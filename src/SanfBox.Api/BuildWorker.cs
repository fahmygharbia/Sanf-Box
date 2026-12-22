using SanfBox.Application.Jobs;

namespace SanfBox.Api;

/// <summary>
/// Leases queued builds and runs them. Until this existed nothing took work out of the queue: a build ran inside the request
/// that asked for it, so a restart lost it and a second instance could not help. The worker leases one job at a time, runs the
/// same build the request runs, and settles the job - complete, or failed with the sentence the build would have shown.
///
/// It leases only its own kind. A queue that hands out whatever is oldest would let a build worker take work it cannot do and
/// leave it half-done, so the kind is part of the claim.
/// </summary>
public sealed class BuildWorker : BackgroundService
{
    /// <summary>How long one lease lasts before another worker may take the job over.</summary>
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(15);

    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(5);

    private readonly IJobQueue? _queue;
    private readonly Func<JobRecord, CancellationToken, Task<string?>> _run;
    private readonly TimeProvider _clock;
    private readonly ILogger<BuildWorker> _logger;
    private readonly SanfBox.Application.Settings.IAccountUsageStore? _usage;

    public BuildWorker(
        IJobQueue? queue,
        Func<JobRecord, CancellationToken, Task<string?>> run,
        TimeProvider clock,
        ILogger<BuildWorker> logger,
        SanfBox.Application.Settings.IAccountUsageStore? usage = null)
    {
        _queue = queue;
        _run = run;
        _clock = clock;
        _logger = logger;
        _usage = usage;
    }

    /// <summary>This process's name in the queue. A restart is a new name, which is how a stale lease is spotted.</summary>
    public string WorkerName { get; } = "build-worker-" + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_queue is null)
        {
            // No database, no queue: the API still serves its routes, and there is nothing here to lease.
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            JobRecord? job;

            try
            {
                job = await _queue.LeaseNextAsync(WorkerName, _clock.GetUtcNow(), Lease, "build", stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception error)
            {
                // A queue that cannot be read is not a reason to stop trying: the next pass may work, and a worker that gives up
                // silently is worse than one that says so and waits.
                _logger.LogError(error, "Leasing a build failed; waiting before trying again");
                await DelayAsync(Idle, stoppingToken).ConfigureAwait(false);
                continue;
            }

            if (job is null)
            {
                await DelayAsync(Idle, stoppingToken).ConfigureAwait(false);
                continue;
            }

            await RunAsync(job, stoppingToken).ConfigureAwait(false);
        }
    }

    /// <summary>Runs one leased job and settles it. Public so a test can drive exactly one pass instead of a loop.</summary>
    public async Task RunAsync(JobRecord job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        try
        {
            var error = await _run(job, cancellationToken).ConfigureAwait(false);

            if (error is null)
            {
                await _queue!.CompleteAsync(job.Id, WorkerName, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await _queue!.FailAsync(job.Id, WorkerName, error, cancellationToken).ConfigureAwait(false);
            }

            await ReleaseAsync(job).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The process is stopping. The lease is left to expire rather than being failed, so the job comes back rather than
            // being recorded as broken by a shutdown.
            throw;
        }
        catch (Exception error)
        {
            _logger.LogError(error, "Build {JobId} threw outside its own guard", LogValue.Escape(job.Id));
            await _queue!
                .FailAsync(job.Id, WorkerName, "البناء وقف: " + error.GetType().Name + " — " + error.Message, CancellationToken.None)
                .ConfigureAwait(false);

            await ReleaseAsync(job).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Gives back the slot this build took. Every settle path calls it, because a slot released only on success is an account that loses
    /// allowance whenever a build fails.
    /// </summary>
    private async Task ReleaseAsync(JobRecord job)
    {
        if (_usage is null || string.IsNullOrWhiteSpace(job.AccountId))
        {
            return;
        }

        await _usage
            .ReleaseAsync(job.AccountId!, SanfBox.Application.Settings.AccountUsageWindow.Build, CancellationToken.None)
            .ConfigureAwait(false);
    }

    private async Task DelayAsync(TimeSpan wait, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(wait, _clock, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Stopping.
        }
    }
}
