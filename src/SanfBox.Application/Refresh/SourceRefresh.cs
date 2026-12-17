namespace SanfBox.Application.Refresh;

/// <summary>What to do with one source on this pass. The three refusals are separate answers because a screen says different
/// things about them: switched off, not due yet, and waiting out a failure.</summary>
public enum SourceRefresh
{
    /// <summary>Read it now.</summary>
    Refresh,

    /// <summary>It failed recently and the backoff has not passed. <see cref="SourceRefreshDecision.RetryAt"/> says when.</summary>
    WaitingForRetry,

    /// <summary>Somebody switched this source off.</summary>
    Paused,

    /// <summary>Read too recently.</summary>
    NotDue,

    /// <summary>The pass's or the day's ceiling is reached.</summary>
    OverBudget,

    /// <summary>The product is not allowed to refresh sources at all: the switch is off. Not the same as a paused source,
    /// and reported separately so nobody goes looking for a source that was switched off when it was the product.</summary>
    Disabled,
}

/// <summary>One source's answer, with the moment a waiting source may be tried again.</summary>
public sealed record SourceRefreshDecision(SourceRefresh Decision, DateTimeOffset? RetryAt)
{
    public bool ShouldRead => Decision == SourceRefresh.Refresh;
}

/// <summary>
/// The rules for one source in one place: the age rules, the failure backoff, and the order between them. A paused source
/// is never read whatever else is true. A source inside its backoff waits even when it is due, because retrying a broken
/// source on every pass is how the day's allowance turns into errors. Only then does the age rule get a say.
/// </summary>
public sealed record SourceRefreshRules(RefreshPolicy Policy, FailureBackoff Backoff)
{
    public static SourceRefreshRules Default { get; } = new(RefreshPolicy.Default, FailureBackoff.Default);

    public SourceRefreshDecision Of(
        RefreshCandidate candidate,
        int consecutiveFailures,
        DateTimeOffset? lastFailureAt,
        DateTimeOffset now,
        int refreshesToday,
        int refreshesThisRun)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        if (candidate.Paused)
        {
            return new SourceRefreshDecision(SourceRefresh.Paused, null);
        }

        if (consecutiveFailures > 0 && lastFailureAt is { } failedAt)
        {
            var wait = Backoff.After(consecutiveFailures);
            var retryAt = failedAt + wait;

            // A failure recorded in the future is as unestablishable as a read in the future: the wait cannot be trusted,
            // so the source waits for a full backoff from now rather than being retried immediately.
            if (retryAt > now || failedAt > now)
            {
                return new SourceRefreshDecision(SourceRefresh.WaitingForRetry, failedAt > now ? now + wait : retryAt);
            }
        }

        return Policy.Decide(candidate.LastRead, now, candidate.Paused, refreshesToday, refreshesThisRun) switch
        {
            RefreshDecision.Due => new SourceRefreshDecision(SourceRefresh.Refresh, null),
            RefreshDecision.NotDue => new SourceRefreshDecision(SourceRefresh.NotDue, null),
            RefreshDecision.Paused => new SourceRefreshDecision(SourceRefresh.Paused, null),
            _ => new SourceRefreshDecision(SourceRefresh.OverBudget, null),
        };
    }
}
