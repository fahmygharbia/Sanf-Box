using System.Globalization;
using SanfBox.Application.Catalogue;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Publishing;

namespace SanfBox.Application.Publishing;

/// <summary>
/// The published row built from the catalogue query the preview reads - the console's own row, which is what a published package
/// has to agree with. It lives here rather than beside the row because the query's row type belongs to this layer; the row it
/// produces is the same type a pack document produces, which is what lets a test compare the two.
///
/// The source address is deliberately not copied: a published package carries no source address, which is the owner's decision and
/// the subject of the leak test.
/// </summary>
public static class PublishedRows
{
    public static PublishedRow FromSearch(OfferSearchRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        return new PublishedRow(
            row.Title ?? "—",
            row.SourceSku,
            row.Category,
            row.Price,
            null,
            row.Currency,
            row.Stock switch
            {
                StockState.Known when row.StockQuantity is { } count => count.ToString(CultureInfo.InvariantCulture),
                StockState.InStock => "متوفر",
                StockState.OutOfStock => "خلص",
                _ => "—",
            },
            row.ReadAt ?? DateTimeOffset.MinValue);
    }
}
