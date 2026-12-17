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
    DateTimeOffset PublishedAt);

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
    public static PublishedPackage For(SanfBoxDocument document, Publication publication, Money? approvedPrice)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(publication);

        var rows = document.Products
            .Select(product => new PublishedRow(
                product.Name ?? "—",
                product.Sku,
                product.Category,
                PriceOf(product.UnitPrice),
                PriceOf(product.CartonPrice),
                CurrencyOf(product),
                product.AvailabilityText,
                product.PublishedAt))
            .ToList();

        return new PublishedPackage(
            document.Supplier.Title,
            publication.Version,
            publication.PublishedAt,
            publication.ExpiresAt,
            approvedPrice is { IsKnown: true } price ? price.Amount : null,
            approvedPrice is { IsKnown: true } known ? known.Currency : null,
            rows);
    }

    private static decimal? PriceOf(Money? money) => money is { IsKnown: true } value ? value.Amount : null;

    private static string? CurrencyOf(ProductEntry product) =>
        product.UnitPrice is { IsKnown: true } unit ? unit.Currency
        : product.CartonPrice is { IsKnown: true } carton ? carton.Currency
        : null;
}
