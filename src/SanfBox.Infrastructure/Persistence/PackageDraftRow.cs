namespace SanfBox.Infrastructure.Persistence;

/// <summary>One package draft as it is stored: the intention, with no rows and no prices of its own.</summary>
public sealed class PackageDraftRow
{
    public required string Id { get; set; }

    public required string AccountId { get; set; }

    /// <summary>The supplier the package is for, or null for every supplier the account has.</summary>
    public string? SupplierId { get; set; }

    /// <summary>
    /// The supplier the version is counted under, never null: the supplier id, or <see cref="SanfBox.Domain.Packaging.PackageSupplierKey.EverySupplier"/>
    /// for a package that covers every supplier. A nullable column could not be indexed the same way on both engines.
    /// </summary>
    public required string SupplierKey { get; set; }

    /// <summary>The formats, comma-joined in the product's own order: a short list that is read whole, never queried by part.</summary>
    public required string Formats { get; set; }

    /// <summary>How many rows the package may carry, or null for no ceiling of its own.</summary>
    public int? RowCap { get; set; }

    public int Version { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The price the operator approved for this package, and the currency it is quoted in. Null until somebody sets one.</summary>
    public decimal? ApprovedPrice { get; set; }

    public string? ApprovedPriceCurrency { get; set; }
}
