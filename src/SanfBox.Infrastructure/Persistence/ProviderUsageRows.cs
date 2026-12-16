namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One provider's count for one UTC day. The day is part of the key rather than a column to filter on, because the
/// question is always "how many today", and a restart inside the same day must read the same number it wrote.
/// </summary>
public sealed class ProviderUsageRow
{
    public string Provider { get; set; } = string.Empty;

    /// <summary>The UTC day this count belongs to, as yyyy-MM-dd: a date the database can index and compare.</summary>
    public string Day { get; set; } = string.Empty;

    public int Calls { get; set; }
}

/// <summary>
/// One paid call that was allowed: the plan's cost record, kept where a restart cannot forget it. It records what was
/// spent, not what the provider charged - the provider's own invoice is the authority on money, and inventing a price
/// here would be a number nobody could check.
/// </summary>
public sealed class ProviderCallRow
{
    public string Id { get; set; } = string.Empty;

    public string Provider { get; set; } = string.Empty;

    public string Day { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    public string Outcome { get; set; } = string.Empty;

    public string? Model { get; set; }
}
