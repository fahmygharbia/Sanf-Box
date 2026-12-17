namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One field of one offer: when it was last looked at and when the value it carries was observed. The key is the pair, so a
/// field cannot have two rows at once, and a field with no row is unknown rather than stale. The state is not stored: it is
/// computed from these timestamps when the row is read, so a row cannot go on claiming to be fresh after the window it was
/// written in has passed.
/// </summary>
public sealed class OfferFieldFreshnessRow
{
    public string OfferId { get; set; } = string.Empty;

    public string Field { get; set; } = string.Empty;

    /// <summary>When this field was last looked at, whether or not the look produced a value.</summary>
    public DateTimeOffset LastCheckedAt { get; set; }

    /// <summary>When the value this field carries was observed at the source. Null when the look produced no value.</summary>
    public DateTimeOffset? ObservedAt { get; set; }
}
