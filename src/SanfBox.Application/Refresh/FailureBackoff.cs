namespace SanfBox.Application.Refresh;

/// <summary>
/// How long to wait before trying a source again after it failed. A source that failed once is worth retrying soon; one
/// that has failed five times in a row is not, and retrying it on every pass is how a broken source turns into a loop that
/// spends the day's allowance on errors.
///
/// The wait doubles per consecutive failure up to a ceiling, and a success resets it - which is the only state that has to
/// be remembered, a count, rather than a schedule.
/// </summary>
public sealed record FailureBackoff(TimeSpan First, TimeSpan Maximum)
{
    /// <summary>Five minutes after the first failure, an hour at the ceiling.</summary>
    public static FailureBackoff Default { get; } = new(TimeSpan.FromMinutes(5), TimeSpan.FromHours(1));

    public FailureBackoff Validated()
    {
        var first = First < TimeSpan.Zero ? TimeSpan.Zero : First;
        return new FailureBackoff(first, Maximum < first ? first : Maximum);
    }

    /// <summary>
    /// How long after a failure to wait, given how many times in a row this source has failed. Zero consecutive failures
    /// means there is nothing to wait for, and a source that has never failed is not held back by this at all.
    /// </summary>
    public TimeSpan After(int consecutiveFailures)
    {
        if (consecutiveFailures <= 0)
        {
            return TimeSpan.Zero;
        }

        var rules = Validated();

        // Doubling is bounded before it is applied: a large count would otherwise overflow the shift and produce a
        // negative wait, which would read as "retry immediately" - the opposite of the intent.
        var doublings = Math.Min(consecutiveFailures - 1, 16);
        var ticks = rules.First.Ticks * (1L << doublings);

        return ticks <= 0 || ticks > rules.Maximum.Ticks ? rules.Maximum : TimeSpan.FromTicks(ticks);
    }

    /// <summary>Whether a source that failed this many times in a row, at that moment, is due for another try now.</summary>
    public bool MayRetry(int consecutiveFailures, DateTimeOffset lastFailureAt, DateTimeOffset now) =>
        now - lastFailureAt >= After(consecutiveFailures);
}
