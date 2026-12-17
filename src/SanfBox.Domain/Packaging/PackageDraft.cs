namespace SanfBox.Domain.Packaging;

/// <summary>
/// A package being prepared, before anything is written: which supplier it is for, which formats it will be delivered in, how
/// many rows it may carry, and the version it is at.
///
/// It is a record of an intention rather than a file. A draft carries no rows and no prices - those are read from the catalogue
/// when the package is built, through the same query the preview uses - so a draft cannot go stale about a price it never held.
/// </summary>
public sealed record PackageDraft(
    string Id,
    string AccountId,
    string? SupplierId,
    IReadOnlyList<string> Formats,
    int? RowCap,
    int Version,
    DateTimeOffset CreatedAt,
    decimal? ApprovedPrice = null,
    string? ApprovedPriceCurrency = null)
{
    /// <summary>
    /// Whether this draft may be published. The plan's own wording is a manually approved price offer, so a package with no approved
    /// price is not a sale: publishing refuses rather than putting a merchant's offer sheet in front of a buyer with no amount on it.
    /// </summary>
    public bool HasApprovedPrice => ApprovedPrice is > 0m && !string.IsNullOrWhiteSpace(ApprovedPriceCurrency);
}

/// <summary>
/// The formats a package can be delivered in, and the one rule that reads them: a format this product cannot write is refused
/// rather than stored and ignored, and the same format named twice is stored once, in the order the product lists them.
/// </summary>
public static class PackageFormats
{
    /// <summary>Every format the exporters can write, in the order a package lists them.</summary>
    public static readonly IReadOnlyList<string> Known = ["pdf", "docx", "xlsx"];

    /// <summary>
    /// The formats a request asked for, normalised: lower case, known ones only, each once, in the product's own order. Null when
    /// nothing usable is left - a draft with no formats is a draft that can deliver nothing, and that is a refusal rather than an
    /// empty record.
    /// </summary>
    public static IReadOnlyList<string>? Normalise(IEnumerable<string?>? requested)
    {
        if (requested is null)
        {
            return null;
        }

        var wanted = requested
            .Where(format => !string.IsNullOrWhiteSpace(format))
            .Select(format => format!.Trim().ToLowerInvariant())
            .ToHashSet(StringComparer.Ordinal);

        var known = Known.Where(wanted.Contains).ToList();
        return known.Count == 0 ? null : known;
    }
}

/// <summary>
/// The one value a draft's version is counted under, so the database can hold it: the supplier the draft is for, or a fixed
/// value of its own for the every-supplier draft. It is never null, which is what makes one unique index work on both engines -
/// a nullable supplier column leaves SQL Server's filtered index and Postgres's null-distinct one each letting the same version
/// exist twice, and not even in the same way as each other.
/// </summary>
public static class PackageSupplierKey
{
    /// <summary>
    /// The fixed value an every-supplier draft carries. No supplier id can be this: an id is an id, and this is not one.
    /// </summary>
    public const string EverySupplier = "*";

    /// <summary>The key a draft is stored and versioned under. Blank is the every-supplier draft rather than a supplier called "".</summary>
    public static string For(string? supplierId) =>
        string.IsNullOrWhiteSpace(supplierId) ? EverySupplier : supplierId.Trim();
}
