using SanfBox.Domain.Catalogue;

namespace SanfBox.Domain.Publishing;

/// <summary>
/// One row as a published package shows it. Every field is named here on purpose: the published package is a selection, not a
/// view over the console's row, so a field added to the console's row later cannot reach a stranger's browser by default.
/// </summary>
public sealed record PublishedRow(
    string Name,
    string? Code,
    string? Category,
    decimal? UnitPrice,
    decimal? CartonPrice,
    string? Currency,
    string? Availability,
    DateTimeOffset PublishedAt)
{
    /// <summary>
    /// One row from a pack document's entry. The other producer is <c>PublishedRows.FromSearch</c> in the application layer, which
    /// reads the catalogue query's row; a test compares the two over the same offer, because a published package that disagrees
    /// with a built one is a merchant seeing something we never built.
    /// </summary>
    public static PublishedRow FromEntry(ProductEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return new PublishedRow(
            entry.Name ?? "—",
            entry.Sku,
            entry.Category,
            entry.UnitPrice is { IsKnown: true } unit ? unit.Amount
                : entry.CartonPrice is { IsKnown: true } carton ? carton.Amount
                : null,
            entry.CartonPrice is { IsKnown: true } boxed ? boxed.Amount : null,
            entry.UnitPrice is { IsKnown: true } unitPrice ? unitPrice.Currency
                : entry.CartonPrice is { IsKnown: true } cartonPrice ? cartonPrice.Currency
                : null,
            entry.AvailabilityText,
            entry.PublishedAt);
    }
}

/// <summary>
/// What a published package shows: every row the console shows, the package's own facts, and the approved price beside them -
/// and nothing else. No source address, no supplier contact details, no handle, no permalink: those stay in the console.
///
/// The owner decided that on 17 December, and the reason is in the shape of this type rather than in a filter somewhere: a
/// package is built by naming what it carries, so a new field on a product row is not published until somebody writes it here.
/// </summary>
public sealed record PublishedPackage(
    string SupplierTitle,
    int Version,
    DateTimeOffset PublishedAt,
    DateTimeOffset ExpiresAt,
    decimal? ApprovedPrice,
    string? ApprovedPriceCurrency,
    IReadOnlyList<PublishedRow> Rows)
{
    /// <summary>
    /// A published package from rows already built. Both producers of a row - a pack document and the catalogue query the preview
    /// reads - come through <see cref="PublishedRow"/> and then through this one factory, so a published package cannot disagree
    /// with the console about the same offers.
    /// </summary>
    public static PublishedPackage From(
        string supplierTitle,
        IReadOnlyList<PublishedRow> rows,
        Publication publication,
        Money? approvedPrice)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(publication);

        return new PublishedPackage(
            supplierTitle,
            publication.Version,
            publication.PublishedAt,
            publication.ExpiresAt,
            approvedPrice is { IsKnown: true } price ? price.Amount : null,
            approvedPrice is { IsKnown: true } known ? known.Currency : null,
            rows);
    }

    /// <summary>A published package from a pack document, through the same row type and the same factory.</summary>
    public static PublishedPackage For(SanfBoxDocument document, Publication publication, Money? approvedPrice)
    {
        ArgumentNullException.ThrowIfNull(document);

        return From(
            document.Supplier.Title,
            document.Products.Select(PublishedRow.FromEntry).ToList(),
            publication,
            approvedPrice);
    }
}
