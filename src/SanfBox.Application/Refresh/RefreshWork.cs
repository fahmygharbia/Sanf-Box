using SanfBox.Application.Jobs;

namespace SanfBox.Application.Refresh;

/// <summary>One source and what this pass will do about it, with whatever is already cached for it.</summary>
public sealed record RefreshWorkItem(
    string Source,
    SourceRefresh Decision,
    CachedReading? Cached,
    DateTimeOffset? RetryAt)
{
    /// <summary>True when the caller should fetch this source now.</summary>
    public bool ShouldFetch => Decision == SourceRefresh.Refresh;
}

/// <summary>
/// One pass, decided: which sources to fetch, which to leave, and for each of them what the cache already holds and how much
/// that reading can be trusted. It decides and does not fetch - the caller owns the reading - so the rules can be tested
/// without a network, and the same decisions are what the scheduler will act on.
///
/// The order matters and is the plan's: paused, then the failure backoff, then the age rule, then the pass's ceiling. A
/// source that is due but inside its backoff waits; a source that is due and cached still gets fetched, because a stale
/// reading is a reason to read again rather than a reason to stop.
/// </summary>
public sealed class RefreshWork
{
    private readonly ReadingCache _cache;
    private readonly SourceRefreshRules _rules;
    private readonly TimeProvider _clock;

    internal RefreshWork(ReadingCache cache, SourceRefreshRules rules, TimeProvider clock)
    {
        _cache = cache;
        _rules = rules;
        _clock = clock;
    }

    /// <summary>
    /// Decides one pass. <paramref name="state"/> gives the failure count and the moment of the last failure per source, and
    /// the counts are what the ceilings are measured against.
    /// </summary>
    public async Task<IReadOnlyList<RefreshWorkItem>> PlanAsync(
        IEnumerable<RefreshCandidate> candidates,
        Func<string, (int Failures, DateTimeOffset? LastFailureAt)> state,
        string account,
        int refreshesToday,
        string scope,
        string version,
        string window,
        string config,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(state);

        var now = _clock.GetUtcNow();
        var work = new List<RefreshWorkItem>();
        var planned = 0;

        // The same order key the planner uses: never-read and future-dated sources count as the oldest, because neither has
        // an age anybody can establish.
        foreach (var candidate in candidates.OrderBy(item => RefreshPlan.OrderKey(item.LastRead, now)))
        {
            var (failures, lastFailureAt) = state(candidate.Source);
            var decision = _rules.Of(candidate, failures, lastFailureAt, now, refreshesToday, planned);

            // The cached reading is reported whatever the decision is: a screen needs to know what it has, and a source
            // that is not being fetched because it is too fresh is exactly the one whose reading is being used.
            var cached = await _cache
                .ReadAsync(candidate.Source, account, scope, version, window, config, CacheKind.Observations, cancellationToken)
                .ConfigureAwait(false);

            if (decision.ShouldRead)
            {
                planned++;
            }

            work.Add(new RefreshWorkItem(candidate.Source, decision.Decision, cached, decision.RetryAt));
        }

        return work;
    }
}
