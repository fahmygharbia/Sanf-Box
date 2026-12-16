namespace SanfBox.Domain.Catalogue;

/// <summary>Whether a person has looked at an extracted value yet.</summary>
public enum ReviewState
{
    Unreviewed,
    Approved,
    Rejected,
}

/// <summary>
/// One field and what proves it. The plan is explicit that a price or a quantity needs visible evidence and that a
/// confidence for a whole row is not evidence for a price: so every field carries its own excerpt or region, its
/// own source, and its own review state.
/// </summary>
public sealed record FieldEvidence
{
    public FieldEvidence(
        string field,
        string? value,
        FieldSource source,
        string? excerpt = null,
        string? region = null,
        double? confidence = null,
        ReviewState review = ReviewState.Unreviewed,
        DateTimeOffset? observedAt = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(field);

        if (confidence is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(confidence), "a confidence is between zero and one");
        }

        if (source == FieldSource.Manual && string.IsNullOrWhiteSpace(excerpt))
        {
            throw new ArgumentException("a manual value says who entered it and why", nameof(excerpt));
        }

        Field = field;
        Value = value;
        Source = source;
        Excerpt = excerpt;
        Region = region;
        Confidence = confidence;
        Review = review;
        ObservedAt = observedAt;
    }

    public string Field { get; }

    /// <summary>The value as extracted. Null means the source did not state it, which is a fact worth keeping.</summary>
    public string? Value { get; }

    public FieldSource Source { get; }

    /// <summary>The words or the cell the value came from, kept so a person can check it.</summary>
    public string? Excerpt { get; }

    /// <summary>Where in an image the value was read, when it was read from one.</summary>
    public string? Region { get; }

    public double? Confidence { get; }

    public ReviewState Review { get; }

    public DateTimeOffset? ObservedAt { get; }

    /// <summary>
    /// True when the value may be published: a person approved it, or it was read from the source's own text and
    /// nothing suggests otherwise. A model's reading needs a person first.
    /// </summary>
    public bool MayPublish => Value is not null
        && (Review == ReviewState.Approved || (Review == ReviewState.Unreviewed && Source == FieldSource.Text));

    /// <summary>The same field after a person looked at it. The reading itself is not rewritten.</summary>
    public FieldEvidence WithReview(ReviewState review) =>
        new(Field, Value, Source, Excerpt, Region, Confidence, review, ObservedAt);
}
