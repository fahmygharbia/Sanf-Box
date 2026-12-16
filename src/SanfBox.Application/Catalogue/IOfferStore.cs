using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Catalogue;

/// <summary>
/// The catalogue store. Every method takes the account asking, and no method reaches a row without it: a revision or
/// a tier is owned by its parent, so a read of a child goes through the root that owns it.
/// </summary>
public interface IOfferStore
{
    Task SaveProductAsync(CatalogueProduct product, CancellationToken cancellationToken);

    Task<CatalogueProduct?> FindProductAsync(string accountId, string productId, CancellationToken cancellationToken);

    Task<IReadOnlyList<CatalogueProduct>> ListProductsAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>Saves an offer and appends any revision it carries that is not stored yet. Revisions are never rewritten.</summary>
    Task SaveOfferAsync(SupplierOffer offer, CancellationToken cancellationToken);

    Task<SupplierOffer?> FindOfferAsync(string accountId, string offerId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SupplierOffer>> ListOffersAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>The revisions of one offer, read through the offer so the account is always checked.</summary>
    Task<IReadOnlyList<OfferPriceRevision>> RevisionsAsync(string accountId, string offerId, CancellationToken cancellationToken);

    /// <summary>The tiers of one revision, read through the revision and its offer so the account is always checked.</summary>
    Task<IReadOnlyList<PriceTier>> TiersAsync(string accountId, string revisionId, CancellationToken cancellationToken);

    Task AddEvidenceAsync(string accountId, string? offerId, string? productId, FieldEvidence evidence, CancellationToken cancellationToken);

    Task<IReadOnlyList<FieldEvidence>> EvidenceAsync(string accountId, string? offerId, string? productId, CancellationToken cancellationToken);
}
