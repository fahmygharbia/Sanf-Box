namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One field of one offer and how fresh it is. The key is the pair, so a field cannot have two states at once, and a field
/// with no row is unknown rather than stale.
/// </summary>
public sealed class OfferFieldFreshnessRow
{
    public string OfferId { get; set; } = string.Empty;

    public string Field { get; set; } = string.Empty;

    /// <summary>When this field was last looked at, whether or not the look produced a value.</summary>
    public DateTimeOffset LastCheckedAt { get; set; }

    /// <summary>When the value this field carries was observed at the source. Null when the look produced no value.</summary>
    public DateTimeOffset? ObservedAt { get; set; }

    /// <summary>Fresh, Stale or Unknown.</summary>
    public string State { get; set; } = string.Empty;
}
