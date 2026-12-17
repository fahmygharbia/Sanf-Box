using System.Globalization;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// A product as stored: identity, the account that owns it, a title that says whether it was inferred, and the two
/// categories kept apart. Variants are their own rows so a product with none stores none rather than an empty list.
/// </summary>
public sealed class CatalogueProductRow
{
    public required string Id { get; set; }

    public required string AccountId { get; set; }

    public required string IdentityKey { get; set; }

    public string? Title { get; set; }

    public bool TitleInferred { get; set; }

    public string? SourceCategory { get; set; }

    public string? ApprovedCategory { get; set; }

    public DateTimeOffset FirstObservedAt { get; set; }
}

/// <summary>One variant name of one product, as the source wrote it.</summary>
public sealed class CatalogueVariantRow
{
    public required string ProductId { get; set; }

    public required string Name { get; set; }
}

/// <summary>
/// One supplier's offer. The SKU is nullable because a source that wrote none has none; stock is a state and an
/// optional count so "we do not know" is storable without becoming a number.
/// </summary>
public sealed class OfferRow
{
    public required string Id { get; set; }

    public required string AccountId { get; set; }

    public required string SupplierId { get; set; }

    public string? ProductId { get; set; }

    public string? SourceSku { get; set; }

    public string? VariantName { get; set; }

    public string? SaleUnit { get; set; }

    public int? UnitsPerCarton { get; set; }

    public int MinimumOrderQuantity { get; set; }

    /// <summary>
    /// Where the minimum order came from. Persisted, because the offer is rebuilt from this row whenever a price is appended:
    /// a source that lived only in memory made "minimum 12" read Fresh after import and Unknown after the first revision.
    /// </summary>
    public FieldSource MinimumOrderSource { get; set; }

    public StockState StockState { get; set; }

    public int? StockQuantity { get; set; }

    public DateTimeOffset? SourceUpdatedAt { get; set; }
}

/// <summary>One reading of an offer's prices at one moment. Revisions are appended, never rewritten.</summary>
public sealed class OfferPriceRevisionRow
{
    public required string Id { get; set; }

    public required string OfferId { get; set; }

    public DateTimeOffset EffectiveAt { get; set; }

    public DateTimeOffset ObservedAt { get; set; }

    public FieldSource Source { get; set; }

    public string? SourceReference { get; set; }
}

/// <summary>One price in one revision, with the band, audience, sale unit and calculated flag that qualify it.</summary>
public sealed class OfferPriceTierRow
{
    public required string Id { get; set; }

    public required string RevisionId { get; set; }

    public PriceKind Kind { get; set; }

    public decimal Amount { get; set; }

    /// <summary>Three capital letters, or null when the source did not state a currency.</summary>
    public string? Currency { get; set; }

    public int MinimumQuantity { get; set; }

    public int? MaximumQuantity { get; set; }

    public string? Audience { get; set; }

    public string? SaleUnit { get; set; }

    public bool Calculated { get; set; }

    public Money ToMoney() => new(Amount, Currency);
}

/// <summary>
/// One field and what proves it, stored beside the offer or the product it belongs to. The excerpt or the region is
/// part of the row, because evidence a person cannot look at is not evidence.
/// </summary>
public sealed class FieldEvidenceRow
{
    public required string Id { get; set; }

    public required string AccountId { get; set; }

    public string? OfferId { get; set; }

    public string? ProductId { get; set; }

    public required string Field { get; set; }

    public string? Value { get; set; }

    public FieldSource Source { get; set; }

    public string? Excerpt { get; set; }

    public string? Region { get; set; }

    public double? Confidence { get; set; }

    public ReviewState Review { get; set; }

    public DateTimeOffset? ObservedAt { get; set; }

    public FieldEvidence ToEvidence() => new(Field, Value, Source, Excerpt, Region, Confidence, Review, ObservedAt);

    public static FieldEvidenceRow From(string id, string accountId, string? offerId, string? productId, FieldEvidence evidence) => new()
    {
        Id = id,
        AccountId = accountId,
        OfferId = offerId,
        ProductId = productId,
        Field = evidence.Field,
        Value = evidence.Value,
        Source = evidence.Source,
        Excerpt = evidence.Excerpt,
        Region = evidence.Region,
        Confidence = evidence.Confidence,
        Review = evidence.Review,
        ObservedAt = evidence.ObservedAt,
    };
}

/// <summary>
/// One product's picture, kept with the product rather than with a build: it is what the viewer reads, and it is what lets a
/// build reuse the bytes instead of downloading them again. The row carries the address the bytes came from, because that
/// address is the signal a build compares before it fetches anything.
///
/// Two products may hold the same picture, so the row points at a content-addressed path that it does not own alone.
/// </summary>
public sealed class ProductPictureRow
{
    public required string Id { get; set; }

    public required string AccountId { get; set; }

    /// <summary>
    /// The product's own identity key - supplier and name - which is what the offer store writes on every product row. The
    /// picture keys on it rather than on a product id because a build reads products before any product row exists, and the
    /// identity is the same value on both sides.
    /// </summary>
    public required string IdentityKey { get; set; }

    /// <summary>The address the bytes came from: the one thing that says whether a build has to fetch again.</summary>
    public required string SourceUrl { get; set; }

    /// <summary>The path in the file store. Content-addressed, so two products can point at the same one.</summary>
    public required string StoredPath { get; set; }

    public required string ContentType { get; set; }

    public required string Digest { get; set; }

    public int ByteSize { get; set; }

    /// <summary>When the source was read for these bytes, not when the row was written.</summary>
    public DateTimeOffset ObservedAt { get; set; }

    public DateTimeOffset StoredAt { get; set; }
}
