using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Catalogue;

/// <summary>
/// The catalogue store. Every method takes the account asking, and no method reaches a row without it: a revision or
/// a tier is owned by its parent, so a read of a child goes through the root that owns it.
/// </summary>
/// <summary>A product with the offer that prices it and the evidence that says where its fields came from.</summary>
public sealed record ProductWithOffer(CatalogueProduct Product, SupplierOffer Offer, IReadOnlyList<FieldEvidence> Evidence);

public interface IOfferStore
{
    /// <summary>
    /// Saves a whole batch as one unit of work: either every product with its offer and evidence is stored, or none of
    /// them is. A batch that fails half way through must not leave products nobody can price.
    /// </summary>
    Task SaveBatchAsync(string accountId, IReadOnlyList<ProductWithOffer> batch, CancellationToken cancellationToken);

    Task SaveProductAsync(CatalogueProduct product, CancellationToken cancellationToken);

    Task<CatalogueProduct?> FindProductAsync(string accountId, string productId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CatalogueProduct>> ListProductsAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves an offer and appends any revision it carries that is not stored yet. Revisions are never rewritten.
    ///
    /// This path does not set the offer's product: it exists for the append-price route, which re-saves a row that already has one.
    /// A new offer goes through <see cref="SaveOfferForProductAsync"/> or <see cref="SaveBatchAsync"/>, so it cannot be written
    /// with no product and then vanish from every name and category filter.
    /// </summary>
    Task SaveOfferAsync(SupplierOffer offer, CancellationToken cancellationToken);

    /// <summary>
    /// Saves an offer against the product it prices, for a product that already exists. The link is the point: a row with no
    /// product is invisible to the name and category filters.
    /// </summary>
    Task SaveOfferForProductAsync(string accountId, string productId, SupplierOffer offer, CancellationToken cancellationToken);

    Task<SupplierOffer?> FindOfferAsync(string accountId, string offerId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SupplierOffer>> ListOffersAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>
    /// The results screen's query: the account's own offers, narrowed by whatever filters are set, one page at a time. It
    /// answers whether there was more, so the screen never shows a short list as if it were the whole catalogue.
    /// </summary>
    Task<OfferSearchResult> SearchAsync(string accountId, OfferSearch search, CancellationToken cancellationToken);

    /// <summary>
    /// The rows a person picked, in the order they picked them, read through the account so an id belonging to someone else
    /// is simply not there. The rows are the results row, so a comparison cannot show a price without the source it came
    /// from and the date it was read.
    /// </summary>
    Task<IReadOnlyList<OfferSearchRow>> CompareAsync(string accountId, IReadOnlyList<string> offerIds, CancellationToken cancellationToken);

    /// <summary>The revisions of one offer, read through the offer so the account is always checked.</summary>
    Task<IReadOnlyList<OfferPriceRevision>> RevisionsAsync(string accountId, string offerId, CancellationToken cancellationToken);

    /// <summary>The tiers of one revision, read through the revision and its offer so the account is always checked.</summary>
    Task<IReadOnlyList<PriceTier>> TiersAsync(string accountId, string revisionId, CancellationToken cancellationToken);

    Task AddEvidenceAsync(string accountId, string? offerId, string? productId, FieldEvidence evidence, CancellationToken cancellationToken);

    Task<IReadOnlyList<FieldEvidence>> EvidenceAsync(string accountId, string? offerId, string? productId, CancellationToken cancellationToken);
}
