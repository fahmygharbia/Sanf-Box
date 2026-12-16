namespace SanfBox.Application.Refresh;

/// <summary>Why a source is or is not due to be read again. The four refusals are separate answers because they call for
/// different things: nothing to do, a source somebody switched off, a ceiling, and a source never read at all.</summary>
public enum RefreshDecision
{
    /// <summary>Read it again now.</summary>
    Due,

    /// <summary>Read too recently: the source's own minimum age has not passed.</summary>
    NotDue,

    /// <summary>Somebody paused this source. A paused source is never fetched, whatever its age.</summary>
    Paused,

    /// <summary>The run's or the day's refresh ceiling is reached. This is the bound that keeps a crawl from spending.</summary>
    OverBudget,
}

/// <summary>
/// When a source is due to be read again, and the two ceilings that bound how often that can happen.
///
/// The rules are deliberately conservative in one direction only: every uncertainty resolves to "do not fetch". A paused
/// source is never fetched even when it is ancient, a ceiling that is reached stops the refresh rather than deferring it,
/// and a source that has never been read is due once - not on every pass, because the caller counts the refresh it is
/// about to do.
/// </summary>
public sealed record RefreshPolicy(TimeSpan MinimumAge, int MaxRefreshesPerRun, int MaxRefreshesPerDay)
{
    /// <summary>Twelve hours between reads of the same source, twenty sources a run, two hundred a day.</summary>
    public static RefreshPolicy Default { get; } = new(TimeSpan.FromHours(12), MaxRefreshesPerRun: 20, MaxRefreshesPerDay: 200);

    /// <summary>A policy whose numbers make no sense is corrected rather than taken literally: a zero ceiling would mean
    /// a source that can never be refreshed, which looks exactly like a broken source.</summary>
    public RefreshPolicy Validated() => this with
    {
        MinimumAge = MinimumAge < TimeSpan.Zero ? TimeSpan.Zero : MinimumAge,
        MaxRefreshesPerRun = Math.Max(1, MaxRefreshesPerRun),
        MaxRefreshesPerDay = Math.Max(1, MaxRefreshesPerDay),
    };

    /// <summary>
    /// Whether this source is due. <paramref name="lastRead"/> is null when the source has never been read, which is the
    /// one case where the minimum age does not apply.
    /// </summary>
    public RefreshDecision Decide(
        DateTimeOffset? lastRead,
        DateTimeOffset now,
        bool paused,
        int refreshesToday,
        int refreshesThisRun)
    {
        var policy = Validated();

        // Paused first: a person switching a source off outranks every other rule here.
        if (paused)
        {
            return RefreshDecision.Paused;
        }

        if (refreshesToday >= policy.MaxRefreshesPerDay || refreshesThisRun >= policy.MaxRefreshesPerRun)
        {
            return RefreshDecision.OverBudget;
        }

        // A source never read, and one whose last read is dated in the future, are the same case: neither has an age
        // anybody can establish, so there is no stored reading to trust and the source is due. This is the same judgement
        // the freshness rule makes from the other side - a reading of unknown age is not presented as current, therefore
        // it has to be read again rather than waited on.
        if (lastRead is null || lastRead.Value > now)
        {
            return RefreshDecision.Due;
        }

        var age = now - lastRead.Value;
        return age < policy.MinimumAge ? RefreshDecision.NotDue : RefreshDecision.Due;
    }
}
