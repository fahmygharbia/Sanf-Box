namespace SanfBox.Infrastructure.Persistence;

/// <summary>One account's count of one kind of use inside one window.</summary>
public sealed class AccountUsageRow
{
    public required string AccountId { get; set; }

    /// <summary>The window, built by <see cref="SanfBox.Application.Settings.AccountUsageWindow"/> so every caller buckets the same way.</summary>
    public required string Window { get; set; }

    public int Count { get; set; }

    /// <summary>
    /// When this row was last touched. A build slot is a concurrency count, so a row whose holder died between taking the slot and
    /// settling the build would be held forever with nothing to release it. The timestamp is what lets a take reclaim a slot whose
    /// holder is gone, without touching one that is still in use.
    /// </summary>
    public DateTimeOffset UpdatedAt { get; set; }
}
