using SanfBox.Domain.Catalogue;

namespace SanfBox.Tests.Unit;

/// <summary>
/// SP-004's acceptance list written as the tests: the same SKU at two suppliers, category kept distinct, a price or
/// a stock line that is unknown rather than zero, EGP against an unknown currency, several tiers, a new price
/// against an old one, observations arriving out of order, a field the source does not state, and reads that do
/// not cross between accounts.
/// </summary>
public sealed class CatalogueModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    private static Money Egp(decimal amount) => new(amount, "EGP");

    private static OfferPriceRevision Revision(
        DateTimeOffset effectiveAt,
        decimal amount,
        string revisionId = "r1",
        DateTimeOffset? observedAt = null,
        PriceKind kind = PriceKind.Unit,
        string? currency = "EGP") =>
        new(
            revisionId,
            [new PriceTier(kind, new Money(amount, currency))],
            effectiveAt,
            observedAt ?? effectiveAt,
            FieldSource.Text);

    private static SupplierOffer OfferWith(params OfferPriceRevision[] revisions) =>
        new("o1", "account-a", "supplier-1", null, null, "piece", null, 1, StockState.Unknown, null, revisions);

    [Fact]
    public void TheSameSkuAtTwoSuppliersIsTwoOffers()
    {
        var first = new SupplierOffer("o1", "account-a", "supplier-1", "SKU-77", null, "piece", null, 1, StockState.Unknown, null, [Revision(Now, 40m)]);
        var second = new SupplierOffer("o2", "account-a", "supplier-2", "SKU-77", null, "piece", null, 1, StockState.Unknown, null, [Revision(Now, 55m)]);

        Assert.Equal(first.SourceSku, second.SourceSku);
        Assert.NotEqual(first.SupplierId, second.SupplierId);
        Assert.NotEqual(first.CurrentPrice(Now).Tiers[0].Price, second.CurrentPrice(Now).Tiers[0].Price);
    }

    [Fact]
    public void TheSourcesCategoryAndTheApprovedCategoryAreKeptApart()
    {
        var product = new CatalogueProduct("p1", "account-a", "id-1", "شاحن", false, "إلكترونيات", null, [], Now);

        Assert.Equal("إلكترونيات", product.SourceCategory);
        Assert.Null(product.ApprovedCategory);
        Assert.Equal("إلكترونيات", product.CategoryForDisplay);

        var approved = product.WithApprovedCategory("شواحن وموبايلات");
        Assert.Equal("إلكترونيات", approved.SourceCategory);
        Assert.Equal("شواحن وموبايلات", approved.CategoryForDisplay);
    }

    [Fact]
    public void AnAbsentPriceIsUnknownAndNeverZero()
    {
        var price = OfferWith().CurrentPrice(Now);

        Assert.False(price.HasPrice);
        Assert.Equal(FreshnessState.Unknown, price.State);
        Assert.Empty(PriceBook.ForQuantity(price, 1));
    }

    [Fact]
    public void AnAmountInAnUnknownCurrencyIsNotAPrice()
    {
        var price = OfferWith(Revision(Now, 40m, currency: null)).CurrentPrice(Now);

        Assert.False(price.HasPrice);
        Assert.Equal(FreshnessState.Unknown, price.State);
        Assert.False(new Money(40m, null).IsKnown);
    }

    [Fact]
    public void AnAbsentStockLineIsUnknownAndAStatedZeroIsOutOfStock()
    {
        var absent = OfferWith();
        var zero = new SupplierOffer("o2", "account-a", "supplier-1", null, null, "piece", null, 1, StockState.Known, 0, []);

        Assert.Equal(StockState.Unknown, absent.StockState);
        Assert.Null(absent.StockQuantity);
        Assert.Equal(0, zero.StockQuantity);
    }

    [Fact]
    public void EachTierAnswersForItsOwnBand()
    {
        var tiers = new List<PriceTier>
        {
            new(PriceKind.Unit, Egp(12m)),
            new(PriceKind.Volume, Egp(10m), minimumQuantity: 12, maximumQuantity: 47),
            new(PriceKind.Volume, Egp(9m), minimumQuantity: 48),
        };
        var offer = new SupplierOffer("o1", "account-a", "supplier-1", null, null, "piece", 12, 1, StockState.Unknown, null,
            [new OfferPriceRevision("r1", tiers, Now, Now, FieldSource.Text)]);

        var price = offer.CurrentPrice(Now);

        Assert.Equal(3, price.Tiers.Count);
        Assert.Equal(12m, Assert.Single(PriceBook.ForQuantity(price, 1)).Price.Amount);
        Assert.Equal(10m, Assert.Single(PriceBook.ForQuantity(price, 12)).Price.Amount);
        Assert.Equal(9m, Assert.Single(PriceBook.ForQuantity(price, 100)).Price.Amount);
    }

    [Fact]
    public void TwoTiersThatOverlapAndDisagreeAnswerNoPrice()
    {
        var tiers = new List<PriceTier>
        {
            new(PriceKind.Volume, Egp(10m), minimumQuantity: 12, maximumQuantity: 48),
            new(PriceKind.Volume, Egp(11m), minimumQuantity: 24, maximumQuantity: 60),
        };
        var offer = new SupplierOffer("o1", "account-a", "supplier-1", null, null, "piece", null, 1, StockState.Unknown, null,
            [new OfferPriceRevision("r1", tiers, Now, Now, FieldSource.Text)]);

        Assert.Empty(PriceBook.ForQuantity(offer.CurrentPrice(Now), 30));
    }

    [Fact]
    public void TheNewestPriceWinsAndTheOldOneStaysReadable()
    {
        var offer = OfferWith(Revision(Now.AddDays(-10), 40m, "r-old"), Revision(Now.AddDays(-1), 45m, "r-new"));

        var price = offer.CurrentPrice(Now);

        Assert.Equal("r-new", price.Revision!.RevisionId);
        Assert.Equal(FreshnessState.Fresh, price.State);
        Assert.Contains(offer.Prices, revision => revision.RevisionId == "r-old");
    }

    [Fact]
    public void AnObservationThatArrivesLateWithAnOlderDateDoesNotBecomeCurrent()
    {
        var price = OfferWith(
                Revision(Now.AddDays(-2), 45m, "r-current", observedAt: Now.AddDays(-2)),
                Revision(Now.AddDays(-20), 30m, "r-late", observedAt: Now))
            .CurrentPrice(Now);

        Assert.Equal("r-current", price.Revision!.RevisionId);
        Assert.Equal(45m, price.Tiers[0].Price.Amount);
    }

    [Fact]
    public void ARevisionDatedAfterTheMomentAskedForIsNotThePriceAtThatMoment()
    {
        var price = OfferWith(Revision(Now.AddDays(5), 99m, "r-future"), Revision(Now.AddDays(-1), 45m, "r-now")).CurrentPrice(Now);

        Assert.Equal("r-now", price.Revision!.RevisionId);
    }

    [Fact]
    public void AnOldPriceIsShownAsStaleRatherThanAsCurrent()
    {
        var price = OfferWith(Revision(Now.AddDays(-90), 40m)).CurrentPrice(Now);

        Assert.Equal(FreshnessState.Stale, price.State);
        Assert.True(price.HasPrice);
    }

    [Fact]
    public void AFieldTheSourceDoesNotStateStaysAbsentRatherThanCopied()
    {
        var evidence = new FieldEvidence("price", null, FieldSource.Text, excerpt: "السعر عند الطلب");

        Assert.Null(evidence.Value);
        Assert.False(evidence.MayPublish);
    }

    [Fact]
    public void AModelReadingNeedsAPersonBeforeItCanPublish()
    {
        var fromModel = new FieldEvidence("price", "40", FieldSource.Vision, region: "0,0,120,40", confidence: 0.62);
        var fromText = new FieldEvidence("price", "40", FieldSource.Text, excerpt: "٤٠ جنيه");

        Assert.False(fromModel.MayPublish);
        Assert.True(fromModel.WithReview(ReviewState.Approved).MayPublish);
        Assert.True(fromText.MayPublish);
    }

    [Fact]
    public void AnOfferBelongsToOneAccountAndSaysSo()
    {
        Assert.True(OfferWith().IsVisibleTo("account-a"));
        Assert.False(OfferWith().IsVisibleTo("account-b"));
    }

    [Fact]
    public void ACartonPriceAndAUnitPriceAreTwoFactsAboutOneOffer()
    {
        var tiers = new List<PriceTier>
        {
            new(PriceKind.Unit, Egp(12m), saleUnit: "piece"),
            new(PriceKind.Carton, Egp(120m), saleUnit: "carton of 12"),
        };
        var offer = new SupplierOffer("o1", "account-a", "supplier-1", null, null, "carton of 12", 12, 12, StockState.Known, 5,
            [new OfferPriceRevision("r1", tiers, Now, Now, FieldSource.Text)]);

        var price = offer.CurrentPrice(Now);

        Assert.Contains(price.Tiers, tier => tier.Kind == PriceKind.Unit && tier.Price.Amount == 12m);
        Assert.Contains(price.Tiers, tier => tier.Kind == PriceKind.Carton && tier.Price.Amount == 120m);
        Assert.Equal(12, offer.UnitsPerCarton);
        Assert.Equal(12, offer.MinimumOrderQuantity);
    }

    [Fact]
    public void ATierThatCannotBeTrueIsRefusedAtConstruction()
    {
        Assert.True(new PriceTier(PriceKind.Unit, Egp(10m), calculated: true).Calculated);
        Assert.Throws<ArgumentException>(() => new PriceTier(PriceKind.Volume, Egp(10m)));
        Assert.Throws<ArgumentException>(() => new PriceTier(PriceKind.Audience, Egp(10m)));
        Assert.Throws<ArgumentException>(() => new PriceTier(PriceKind.Unit, new Money(10m, "egp")));
        Assert.Throws<ArgumentOutOfRangeException>(() => new Money(-1m, "EGP"));
    }
}
