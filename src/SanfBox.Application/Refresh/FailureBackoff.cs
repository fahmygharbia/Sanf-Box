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

        // The doubling count is bounded, and the multiplication is guarded before it happens rather than inspected after:
        // checking the product is already too late, because a wrapped product can land on a small positive number and a
        // backoff would then hand back a wait shorter than the first failure's - the opposite of what a backoff is for.
        var multiplier = 1L << Math.Min(consecutiveFailures - 1, 16);

        if (rules.First.Ticks > rules.Maximum.Ticks / multiplier)
        {
            return rules.Maximum;
        }

        var ticks = rules.First.Ticks * multiplier;
        return ticks >= rules.Maximum.Ticks ? rules.Maximum : TimeSpan.FromTicks(ticks);
    }

    /// <summary>Whether a source that failed this many times in a row, at that moment, is due for another try now.</summary>
    public bool MayRetry(int consecutiveFailures, DateTimeOffset lastFailureAt, DateTimeOffset now) =>
        now - lastFailureAt >= After(consecutiveFailures);
}
