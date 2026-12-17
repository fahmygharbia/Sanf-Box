using SanfBox.Application.Catalogue;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The rule that decides which of an offer's fields get a freshness reading. It is tested without a database because the
/// rule, not the storage, is where a field gets a date it never had.
/// </summary>
public sealed class OfferFieldReadingsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    private static OfferPriceRevision Revision(params PriceTier[] tiers) =>
        new("revision-1", tiers, Now.AddHours(-2), Now.AddHours(-2), FieldSource.Text, "https://shop.example/post/1");

    private static readonly PriceTier[] TwoTiers =
    [
        new PriceTier(PriceKind.Unit, new Money(12m, "EGP"), saleUnit: "piece"),
        new PriceTier(PriceKind.Volume, new Money(10m, "EGP"), minimumQuantity: 12),
    ];

    [Fact]
    public void AFieldTheOfferStatesIsObservedNow()
    {
        var offer = new SupplierOffer("offer-1", "account-a", "supplier-1", "SKU-1", null, "carton of 12", 12, 6, StockState.Known, 5, [Revision(TwoTiers)], minimumOrderSource: FieldSource.Text);

        var readings = OfferFieldReadings.Of(offer, Now).ToDictionary(reading => reading.Field, StringComparer.Ordinal);

        Assert.Equal(Now.AddHours(-2), readings["price"].ObservedAt);
        Assert.Equal(Now.AddHours(-2), readings["tier"].ObservedAt);
        Assert.Equal(Now, readings["minimumOrder"].ObservedAt);
        Assert.Equal(Now, readings["carton"].ObservedAt);
        Assert.Equal(Now, readings["stock"].ObservedAt);
        Assert.All(readings.Values, reading => Assert.Equal("offer-1", reading.OfferId));
    }

    [Fact]
    public void AFieldTheOfferDoesNotStateCarriesNoObservation()
    {
        // No price, no carton, no stock, one tier: four of the five fields were never stated, and none of them may borrow
        // the save time to look read.
        var offer = new SupplierOffer("offer-2", "account-a", "supplier-1", "SKU-2", null, null, null, 1, StockState.Unknown, null, []);

        var readings = OfferFieldReadings.Of(offer, Now).ToDictionary(reading => reading.Field, StringComparer.Ordinal);

        Assert.Null(readings["minimumOrder"].ObservedAt);
        Assert.Null(readings["price"].ObservedAt);
        Assert.Null(readings["carton"].ObservedAt);
        Assert.Null(readings["stock"].ObservedAt);
        Assert.Null(readings["tier"].ObservedAt);
        Assert.All(readings.Values, reading => Assert.Equal(FreshnessState.Unknown, reading.State));
    }

    [Fact]
    public void AMinimumOrderNobodyStatedIsNotAReading()
    {
        // The quantity is never null - a sale is at least one thing - so a floor substituted by the validator would
        // otherwise record a fresh reading of a minimum order no file ever had.
        var offer = new SupplierOffer("offer-4", "account-a", "supplier-1", "SKU-4", null, null, null, 1, StockState.Unknown, null, []);

        var readings = OfferFieldReadings.Of(offer, Now).ToDictionary(reading => reading.Field, StringComparer.Ordinal);

        Assert.Equal(FieldSource.None, offer.MinimumOrderSource);
        Assert.Null(readings["minimumOrder"].ObservedAt);
    }

    [Fact]
    public void AUnitPriceBesideACartonPriceIsNotATierReading()
    {
        // Carton, wholesale, retail and online are ways to buy one thing, not quantity breaks: only a band that starts above
        // one or ends anywhere is a tier.
        var kinds = new[]
        {
            new PriceTier(PriceKind.Unit, new Money(12m, "EGP"), saleUnit: "piece"),
            new PriceTier(PriceKind.Carton, new Money(120m, "EGP"), saleUnit: "carton"),
        };
        var offer = new SupplierOffer("offer-5", "account-a", "supplier-1", "SKU-5", null, null, null, 1, StockState.Unknown, null, [Revision(kinds)]);

        var readings = OfferFieldReadings.Of(offer, Now).ToDictionary(reading => reading.Field, StringComparer.Ordinal);

        Assert.Equal(Now.AddHours(-2), readings["price"].ObservedAt);
        Assert.Null(readings["tier"].ObservedAt);
    }

    [Fact]
    public void OnePriceForOneUnitIsNotATierReading()
    {
        var offer = new SupplierOffer("offer-3", "account-a", "supplier-1", "SKU-3", null, null, null, 1, StockState.Unknown, null, [Revision(TwoTiers[0])]);

        var readings = OfferFieldReadings.Of(offer, Now).ToDictionary(reading => reading.Field, StringComparer.Ordinal);

        Assert.Equal(Now.AddHours(-2), readings["price"].ObservedAt);
        Assert.Null(readings["tier"].ObservedAt);
    }
}
