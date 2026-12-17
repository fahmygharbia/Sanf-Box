using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Catalogue;

/// <summary>
/// Which of an offer's fields a saved offer actually states, and when each was observed. This is the rule, kept out of the
/// store so it can be tested without a database: a field the offer does not state gets no observation, and a field with no
/// observation reads back Unknown rather than a date somebody filled in to make the row look complete.
///
/// A store adapter can establish price, the shop's stock count and its availability words, and nothing about minimum order,
/// carton quantity or tier, because shops do not publish them; an imported supplier row establishes price, minimum order,
/// carton quantity and stock. The list here is whatever the offer in hand carries, so both shapes are recorded honestly
/// rather than a missing field being written as a default.
/// </summary>
public static class OfferFieldReadings
{
    /// <summary>Price, minimum order, carton, stock and tier: every field the plan asks for, each only when the offer states it.</summary>
    public static IReadOnlyList<OfferFieldFreshness> Of(SupplierOffer offer, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(offer);

        var latest = offer.Prices.Count == 0 ? null : offer.Prices.MaxBy(revision => revision.ObservedAt);

        // A tier is only a reading when the offer states more than one price for the same unit.
        var tiered = latest is { Tiers.Count: > 1 };

        return
        [
            Row("price", latest?.ObservedAt),
            Row("minimumOrder", now),
            Row("carton", offer.UnitsPerCarton is null ? null : now),
            Row("stock", offer.StockQuantity is null ? null : now),
            Row("tier", tiered ? latest!.ObservedAt : null),
        ];

        OfferFieldFreshness Row(string field, DateTimeOffset? observedAt) =>
            new(offer.OfferId, field, now, observedAt, FreshnessState.Unknown);
    }
}
