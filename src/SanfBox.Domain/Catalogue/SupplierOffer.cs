namespace SanfBox.Domain.Catalogue;

/// <summary>Whether a source said anything about stock. A missing stock line is not "in stock".</summary>
public enum StockState
{
    Unknown,
    InStock,
    OutOfStock,

    /// <summary>A count the source stated, kept as a number rather than flattened into "in stock".</summary>
    Known,
}

/// <summary>
/// One supplier's offer: the thing that actually has a price. It carries the source's own SKU, the variant, what
/// one sale unit is, the smallest quantity the supplier will sell, and its price revisions.
/// </summary>
public sealed record SupplierOffer
{
    public SupplierOffer(
        string offerId,
        string accountId,
        string supplierId,
        string? sourceSku,
        string? variantName,
        string? saleUnit,
        int? unitsPerCarton,
        int minimumOrderQuantity,
        StockState stockState,
        int? stockQuantity,
        IReadOnlyList<OfferPriceRevision> prices,
        DateTimeOffset? sourceUpdatedAt = null,
        FieldSource minimumOrderSource = FieldSource.None)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(offerId);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);
        ArgumentNullException.ThrowIfNull(prices);

        if (minimumOrderQuantity < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumOrderQuantity), "the smallest sale is at least one");
        }

        if (unitsPerCarton is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(unitsPerCarton), "a carton holds at least one");
        }

        if (stockState == StockState.Known && stockQuantity is null)
        {
            throw new ArgumentException("a stated stock count needs the count", nameof(stockQuantity));
        }

        OfferId = offerId;
        AccountId = accountId;
        SupplierId = supplierId;
        SourceSku = sourceSku;
        VariantName = variantName;
        SaleUnit = saleUnit;
        UnitsPerCarton = unitsPerCarton;
        MinimumOrderQuantity = minimumOrderQuantity;
        StockState = stockState;
        StockQuantity = stockState == StockState.Known ? stockQuantity : null;
        Prices = prices;
        SourceUpdatedAt = sourceUpdatedAt;
        MinimumOrderSource = minimumOrderSource;
    }

    public string OfferId { get; }

    /// <summary>The account that owns this row. Every read is scoped by it; nothing is shared by accident.</summary>
    public string AccountId { get; }

    public string SupplierId { get; }

    /// <summary>The SKU exactly as the source wrote it, or null when it wrote none. Never generated.</summary>
    public string? SourceSku { get; }

    public string? VariantName { get; }

    /// <summary>What the supplier sells as one thing: a piece, a carton of twelve, a kilo.</summary>
    public string? SaleUnit { get; }

    public int? UnitsPerCarton { get; }

    public int MinimumOrderQuantity { get; }

    public StockState StockState { get; }

    public int? StockQuantity { get; }

    public IReadOnlyList<OfferPriceRevision> Prices { get; }

    /// <summary>When the source said it last changed. Null is not "now".</summary>
    public DateTimeOffset? SourceUpdatedAt { get; }

    /// <summary>
    /// Where the minimum order came from, and <see cref="FieldSource.None"/> when nothing stated one. The quantity itself is
    /// never null - a sale is at least one thing - so this is the only way to tell "the file said 1" from "the file said
    /// nothing and 1 is the floor". Without it a fresh reading gets recorded for a minimum order nobody stated.
    /// </summary>
    public FieldSource MinimumOrderSource { get; }

    /// <summary>True when this offer belongs to the account asking. The one scope rule, in one place.</summary>
    public bool IsVisibleTo(string accountId) => string.Equals(AccountId, accountId, StringComparison.Ordinal);

    /// <summary>The current price and how fresh it is, by the book's rule rather than by row order.</summary>
    public SelectedPrice CurrentPrice(DateTimeOffset asOf, TimeSpan? window = null) =>
        PriceBook.Select(Prices, asOf, window);
}

/// <summary>
/// A product as the catalogue knows it: identity that survives the supplier changing the listing, a title that
/// says whether it was inferred, and the category the source printed kept apart from the category a person approved.
/// </summary>
public sealed record CatalogueProduct
{
    public CatalogueProduct(
        string productId,
        string accountId,
        string identityKey,
        string? title,
        bool titleInferred,
        string? sourceCategory,
        string? approvedCategory,
        IReadOnlyList<string> variantNames,
        DateTimeOffset firstObservedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(productId);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(identityKey);
        ArgumentNullException.ThrowIfNull(variantNames);

        ProductId = productId;
        AccountId = accountId;
        IdentityKey = identityKey;
        Title = title;
        TitleInferred = titleInferred;
        SourceCategory = sourceCategory;
        ApprovedCategory = approvedCategory;
        VariantNames = variantNames;
        FirstObservedAt = firstObservedAt;
    }

    public string ProductId { get; }

    public string AccountId { get; }

    /// <summary>
    /// What makes two offers the same product, built from what the source actually said and stable across
    /// re-imports so an offer can be re-pointed without losing its history.
    /// </summary>
    public string IdentityKey { get; }

    public string? Title { get; }

    /// <summary>True when the title was inferred rather than read. An inferred title is labelled, not presented as fact.</summary>
    public bool TitleInferred { get; }

    /// <summary>The category the source printed, kept exactly as printed. Null when it printed none.</summary>
    public string? SourceCategory { get; }

    /// <summary>The category a person approved. Null until somebody approved one; never filled in by inference.</summary>
    public string? ApprovedCategory { get; }

    public IReadOnlyList<string> VariantNames { get; }

    public DateTimeOffset FirstObservedAt { get; }

    /// <summary>Which category to show: the approved one when there is one, otherwise the source's own words.</summary>
    public string? CategoryForDisplay => ApprovedCategory ?? SourceCategory;

    public bool IsVisibleTo(string accountId) => string.Equals(AccountId, accountId, StringComparison.Ordinal);

    /// <summary>The same product with a category a person approved. The source's own words stay untouched.</summary>
    public CatalogueProduct WithApprovedCategory(string category) =>
        new(ProductId, AccountId, IdentityKey, Title, TitleInferred, SourceCategory, category, VariantNames, FirstObservedAt);
}
