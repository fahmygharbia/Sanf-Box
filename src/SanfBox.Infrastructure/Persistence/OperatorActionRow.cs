namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One decision a person made about one row, kept where a restart cannot forget it. The plan asks for overrides to be
/// checked and their history retained, so this is append-only: nothing here is ever updated in place, and a later
/// decision is another row.
/// </summary>
public sealed class OperatorActionRow
{
    public string Id { get; set; } = string.Empty;

    /// <summary>Which row the decision is about, as the pack builder names it.</summary>
    public string RowKey { get; set; } = string.Empty;

    /// <summary>The kind of decision: Approve, Correct, Suppress, Restore.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Who made it. A record without a name proves nothing, so this is never empty.</summary>
    public string Operator { get; set; } = string.Empty;

    public DateTimeOffset At { get; set; }

    /// <summary>Why. Required for every kind: a correction nobody explained cannot be reviewed later.</summary>
    public string Reason { get; set; } = string.Empty;

    public string? Field { get; set; }

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }

    /// <summary>What the person was looking at: an excerpt, a region, or a link. Kept so the decision can be checked.</summary>
    public string? Evidence { get; set; }
}
