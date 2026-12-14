using SanfBox.Domain.Catalogue;

namespace SanfBox.Domain.Extraction;

/// <summary>Everything the post's own text states, with the evidence for each price.</summary>
public sealed record ParsedPost
{
    public static ParsedPost Empty { get; } = new();

    public string? Name { get; init; }

    /// <summary>Why the text's first candidate line was refused as a name, when it was.</summary>
    public ProductNameVerdict? NameRejection { get; init; }

    /// <summary>The refused line itself, kept so a person can see what the post said.</summary>
    public string? RejectedNameSample { get; init; }

    public string? Sku { get; init; }

    public int? Quantity { get; init; }

    public int? UnitsPerCarton { get; init; }

    public IReadOnlyList<PriceReading> Prices { get; init; } = [];

    public PriceReading? UnitPrice => Prices.FirstOrDefault(price => price.Kind == PriceKind.Unit);

    public PriceReading? CartonPrice => Prices.FirstOrDefault(price => price.Kind == PriceKind.Carton);

    public bool FoundAnything => Name is not null || Prices.Count > 0 || UnitsPerCarton is not null;
}
