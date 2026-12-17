using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Refresh;

/// <summary>
/// One channel's refresh, end to end: decide which posts are due from the cache's point of view, read the channel, and store
/// what came back. It exists so the caller does not have to hold the plan, the runner and the reader in the right order -
/// that order is the rule, and it is written once here.
/// </summary>
public sealed class ChannelRefresh
{
    private readonly RefreshWork _work;
    private readonly RefreshRunner _runner;
    private readonly ChannelReading _reading;

    internal ChannelRefresh(RefreshWork work, RefreshRunner runner, ChannelReading reading)
    {
        _work = work;
        _runner = runner;
        _reading = reading;
    }

    /// <summary>
    /// Refreshes one channel if it is due. The cache window is the caller's key for "which reading this is" - "30d" for a
    /// month's posts - and it is separate from the post window because they answer different questions: one is the identity
    /// of the cached reading, the other is how far back to read.
    /// </summary>
    public async Task<IReadOnlyList<(RefreshWorkItem Plan, RefreshResult Result)>> RunAsync(
        ChannelHandle handle,
        ChannelPostWindow postWindow,
        Func<string, (int Failures, DateTimeOffset? LastFailureAt)> state,
        string account,
        int refreshesToday,
        string scope,
        string version,
        string cacheWindow,
        string config,
        CancellationToken cancellationToken)
    {
        var plan = await _work
            .PlanAsync(
                [new RefreshCandidate(handle.Value, null)],
                state,
                account,
                refreshesToday,
                scope,
                version,
                cacheWindow,
                config,
                cancellationToken)
            .ConfigureAwait(false);

        var results = await _runner
            .RunAsync(
                plan,
                _ => _reading.ReadAsync(handle, postWindow, cancellationToken),
                account,
                scope,
                version,
                cacheWindow,
                config,
                cancellationToken)
            .ConfigureAwait(false);

        // The decision travels with the result: a caller that only had the results could not tell "not due" from "over
        // budget" from "waiting out a failure", and those are the answers a person running a pass needs.
        return [.. plan.Zip(results, (item, result) => (item, result))];
    }
}
