namespace SanfBox.Domain.Catalogue;

/// <summary>
/// One price as one source stated it, with everything that qualifies it: what it buys, the band it applies to,
/// who it is for, and whether it was calculated rather than read.
/// </summary>
public sealed record PriceTier
{
    public PriceTier(
        PriceKind kind,
        Money price,
        int minimumQuantity = 1,
        int? maximumQuantity = null,
        string? audience = null,
        string? saleUnit = null,
        bool calculated = false)
    {
        if (minimumQuantity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumQuantity), "a price applies to at least one");
        }

        if (maximumQuantity is { } maximum && maximum < minimumQuantity)
        {
            throw new ArgumentException("a band cannot end before it starts", nameof(maximumQuantity));
        }

        if (kind == PriceKind.Volume && maximumQuantity is null && minimumQuantity == 1)
        {
            throw new ArgumentException("a volume price needs a band or a minimum quantity", nameof(kind));
        }

        if (kind == PriceKind.Audience && string.IsNullOrWhiteSpace(audience))
        {
            throw new ArgumentException("an audience price has to say who it is for", nameof(audience));
        }

        Kind = kind;
        Price = price;
        MinimumQuantity = minimumQuantity;
        MaximumQuantity = maximumQuantity;
        Audience = audience;
        SaleUnit = saleUnit;
        Calculated = calculated;
    }

    public PriceKind Kind { get; }

    public Money Price { get; }

    public int MinimumQuantity { get; }

    public int? MaximumQuantity { get; }

    /// <summary>The audience this price is for, or null when it is for anyone.</summary>
    public string? Audience { get; }

    /// <summary>What one unit of this price is, when the source says: a piece, a carton of twelve, a kilo.</summary>
    public string? SaleUnit { get; }

    /// <summary>True when the number was computed from another price rather than read from the source.</summary>
    public bool Calculated { get; }

    /// <summary>True when this tier applies to that quantity.</summary>
    public bool Covers(int quantity) =>
        quantity >= MinimumQuantity && (MaximumQuantity is null || quantity <= MaximumQuantity);

    /// <summary>
    /// True when the two tiers can both be true at once. Two prices of the same kind, audience and unit with
    /// overlapping bands are a contradiction for the source to settle, not something to average.
    /// </summary>
    public bool Overlaps(PriceTier other) =>
        Kind == other.Kind
        && string.Equals(Audience, other.Audience, StringComparison.Ordinal)
        && string.Equals(SaleUnit, other.SaleUnit, StringComparison.Ordinal)
        && MinimumQuantity <= (other.MaximumQuantity ?? int.MaxValue)
        && other.MinimumQuantity <= (MaximumQuantity ?? int.MaxValue);
}
