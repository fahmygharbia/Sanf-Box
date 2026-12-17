namespace SanfBox.Infrastructure.Persistence;

/// <summary>One account's count of one kind of use inside one window.</summary>
public sealed class AccountUsageRow
{
    public required string AccountId { get; set; }

    /// <summary>The window, built by <see cref="SanfBox.Application.Settings.AccountUsageWindow"/> so every caller buckets the same way.</summary>
    public required string Window { get; set; }

    public int Count { get; set; }
}
