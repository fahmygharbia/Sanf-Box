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
/// rather than a missing field being written as a default - which is why the minimum order needs
/// <see cref="SupplierOffer.MinimumOrderSource"/>: the quantity is never null, and one substituted by the validator is not a
/// reading.
/// </summary>
public static class OfferFieldReadings
{
    /// <summary>Price, minimum order, carton, stock and tier: every field the plan asks for, each only when the offer states it.</summary>
    public static IReadOnlyList<OfferFieldFreshness> Of(SupplierOffer offer, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(offer);

        var latest = offer.Prices.Count == 0 ? null : offer.Prices.MaxBy(revision => revision.ObservedAt);

        // A tier is a quantity break, not a second price kind: a unit price beside a carton price is two ways to buy one
        // thing, while a price at 1+ and another at 12+ is a tier. Only a stated quantity range makes one.
        // A minimum quantity of one is the default every tier carries, so it says nothing; a band that starts above one or
        // ends anywhere is a break in the price by quantity.
        var tiered = latest is { Tiers: var tiers }
            && tiers.Any(tier => tier.MinimumQuantity > 1 || tier.MaximumQuantity is not null);

        return
        [
            Row("price", latest?.ObservedAt),
            Row("minimumOrder", offer.MinimumOrderSource == FieldSource.None ? null : now),
            Row("carton", offer.UnitsPerCarton is null ? null : now),
            Row("stock", offer.StockQuantity is null ? null : now),
            Row("tier", tiered ? latest!.ObservedAt : null),
        ];

        OfferFieldFreshness Row(string field, DateTimeOffset? observedAt) =>
            new(offer.OfferId, field, now, observedAt, FreshnessState.Unknown);
    }
}
