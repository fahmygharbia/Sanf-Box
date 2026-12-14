using SupplierPack.Domain.Catalogue;

namespace SupplierPack.Domain.Extraction;

/// <summary>Everything the post's own text states, with the evidence for each price.</summary>
public sealed record ParsedPost
{
    public static ParsedPost Empty { get; } = new();

    public string? Name { get; init; }

    public string? Sku { get; init; }

    public int? Quantity { get; init; }

    public int? UnitsPerCarton { get; init; }

    public IReadOnlyList<PriceReading> Prices { get; init; } = [];

    public PriceReading? UnitPrice => Prices.FirstOrDefault(price => price.Kind == PriceKind.Unit);

    public PriceReading? CartonPrice => Prices.FirstOrDefault(price => price.Kind == PriceKind.Carton);

    public bool FoundAnything => Name is not null || Prices.Count > 0 || UnitsPerCarton is not null;
}
