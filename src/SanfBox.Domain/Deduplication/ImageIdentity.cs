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

    /// <summary>
    /// True when these two pictures may be the same product: the same supplier, and that supplier named at all. Two
    /// pictures with no supplier are never the same offer - an empty value is a missing identity, and treating it as a
    /// shared key would quietly merge every supplier into one.
    /// </summary>
    public bool SameOfferAs(ImageIdentity other)
    {
        ArgumentNullException.ThrowIfNull(other);

        return !string.IsNullOrWhiteSpace(Supplier)
            && string.Equals(Supplier, other.Supplier, StringComparison.OrdinalIgnoreCase);
    }
}
