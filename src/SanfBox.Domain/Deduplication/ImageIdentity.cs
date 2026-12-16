namespace SanfBox.Domain.Deduplication;

/// <summary>
/// One post's picture, as the clusterer sees it. The supplier is part of the identity on purpose: two sellers offering
/// the same stock photo are two offers, not one product, and a merge across them would show a buyer a price that belongs
/// to somebody else.
/// </summary>
public sealed record ImageIdentity(long PostId, string? ContentHash, PerceptualHash? Hash)
{
    /// <summary>The supplier this picture came from. Null only where there is no supplier to speak of.</summary>
    public string? Supplier { get; init; }

    /// <summary>True when these two pictures may be the same product: same supplier, and nothing else rules it out.</summary>
    public bool SameOfferAs(ImageIdentity other) =>
        string.Equals(Supplier ?? string.Empty, other.Supplier ?? string.Empty, StringComparison.OrdinalIgnoreCase);
}
