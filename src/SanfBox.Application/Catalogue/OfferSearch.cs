using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Catalogue;

/// <summary>
/// What a person is looking for in their own catalogue: the filters the results screen offers, and a page cap so a search
/// never answers with the whole table.
///
/// Every filter is optional and they narrow together. The cap is a page, not a limit on the search: the answer says whether
/// there was more, so the screen can offer to narrow rather than present a short list as if it were everything.
/// </summary>
public sealed record OfferSearch
{
    public const int MinCap = 1;
    public const int MaxCap = 200;
    public const int DefaultCap = 50;

    public string? SupplierId { get; init; }

    /// <summary>The product's own category, approved when a person corrected it, otherwise what the source said.</summary>
    public string? Category { get; init; }

    public string? Sku { get; init; }

    public string? Name { get; init; }

    public string? Unit { get; init; }

    public decimal? MinPrice { get; init; }

    public decimal? MaxPrice { get; init; }

    public int Cap { get; init; } = DefaultCap;

    /// <summary>The cap this search is allowed: a request for a thousand rows is answered with the ceiling, not attempted.</summary>
    public int BoundedCap => Math.Clamp(Cap, MinCap, MaxCap);
}

/// <summary>
/// One row of a result, with the two facts that must never be dropped from it: where the numbers came from, and when that
/// reading was taken. They travel with the row rather than being looked up later, because a table that can lose them is a
/// table that will.
/// </summary>
public sealed record OfferSearchRow(
    string OfferId,
    string SupplierId,

    /// <summary>
    /// The supplier's name, so a screen never has to print an identifier in a column headed "supplier". Null when the
    /// supplier row is gone: the screen then says so rather than inventing a name.
    /// </summary>
    string? SupplierTitle,
    string? ProductId,
    string? Title,
    string? Category,
    string? SourceSku,
    string? VariantName,
    string? SaleUnit,
    decimal? Price,
    string? Currency,
    StockState Stock,
    int? StockQuantity,
    DateTimeOffset? ReadAt,
    string? SourceReference);

/// <summary>
/// The page, whether the search found more than it, and how many of the account's offers carry no product at all.
///
/// That last number exists because an offer written without its product - a manual entry, an import row - is invisible to the
/// name and category filters while still appearing in an unfiltered list. It is a real hole rather than a screen's business,
/// and until it is closed the answer says so instead of quietly returning fewer rows than the person has.
/// </summary>
public sealed record OfferSearchResult(IReadOnlyList<OfferSearchRow> Rows, bool More, int Cap, int Unlinked = 0);
