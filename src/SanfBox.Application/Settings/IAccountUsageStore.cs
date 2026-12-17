namespace SanfBox.Application.Settings;

/// <summary>
/// The one rule for which window a usage count belongs to: the UTC hour it happened in, named the same way by every caller. Two callers
/// that bucket differently would each think they had the whole allowance, which is how a limit stops being a limit.
/// </summary>
public static class AccountUsageWindow
{
    public const string ExportPrefix = "export";

    /// <summary>
    /// The window a build slot lives in. A build is not counted per hour: what the limit bounds is how many run at the same time, so the
    /// count is taken when a build starts and given back when it settles, all under one name for the account.
    /// </summary>
    public const string Build = "build";

    /// <summary>
    /// How long a build slot may sit untouched before a take reclaims it. The worker's lease on a queued build is fifteen minutes, and
    /// nothing in this product bounds a build's wall-clock time, so the reclaim is deliberately far beyond any plausible build rather
    /// than tight: a slot untouched for two hours belongs to a process that is gone, and clearing it is better than a merchant who can
    /// never build again. The cost of being too generous is one leaked slot for two hours; the cost of being too tight is two builds
    /// running where the limit allowed one.
    /// </summary>
    public static readonly TimeSpan SlotStaleAfter = TimeSpan.FromHours(2);

    public static string Hour(string prefix, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        return prefix + ":" + now.UtcDateTime.ToString("yyyyMMddHH", System.Globalization.CultureInfo.InvariantCulture);
    }
}

/// <summary>
/// Counting what an account has done inside a window, and refusing past a limit. The refusal has to be part of the count rather than a
/// check before it: two requests that both read "two of three used" would both proceed, and the third and fourth would both succeed.
/// </summary>
public interface IAccountUsageStore
{
    /// <summary>
    /// Counts one use and answers whether it was allowed. Atomic: a caller either gets a slot or does not, and the count never exceeds the
    /// limit however many requests arrive at once.
    /// </summary>
    Task<bool> TryConsumeAsync(string accountId, string window, int limit, CancellationToken cancellationToken);

    /// <summary>How many uses this window has recorded, for a screen that has to say what is left.</summary>
    Task<int> CountAsync(string accountId, string window, CancellationToken cancellationToken);

    /// <summary>
    /// Gives a slot back when the work it was taken for has settled, however it settled. A slot released only on success is an account
    /// that loses one build's worth of allowance every time a build fails, and a slot never released is an account that can never build
    /// again - so every settle path calls this, and the count never goes below zero.
    /// </summary>
    Task ReleaseAsync(string accountId, string window, CancellationToken cancellationToken);

    /// <summary>
    /// Takes a slot for work that is held until it settles, reclaiming any slot in this window whose holder has gone quiet for longer than
    /// <paramref name="staleAfter"/>. Same increment-and-refuse as <see cref="TryConsumeAsync"/>, plus the timestamp that makes a leaked
    /// slot recoverable.
    /// </summary>
    Task<bool> TryAcquireSlotAsync(
        string accountId,
        string window,
        int limit,
        DateTimeOffset now,
        TimeSpan staleAfter,
        CancellationToken cancellationToken);
}
