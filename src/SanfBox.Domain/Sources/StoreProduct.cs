using SanfBox.Domain.Catalogue;

namespace SanfBox.Domain.Sources;

/// <summary>
/// One product as a shop publishes it, in the tool's own words rather than the platform's. Every
/// adapter fills this, so the pack is built once and never per platform.
/// </summary>
public sealed record StoreProduct
{
    public required string ExternalId { get; init; }

    public required string Url { get; init; }

    public string? Name { get; init; }

    public string? Sku { get; init; }

    /// <summary>Stock as the shop states it, and only when the shop really states it.</summary>
    public int? Quantity { get; init; }

    public Money? Price { get; init; }

    public string? ImageUrl { get; init; }

    public string? Category { get; init; }

    /// <summary>The shop's own words about stock, when it publishes them.</summary>
    public string? Availability { get; init; }

    public DateTimeOffset? UpdatedAt { get; init; }
}
