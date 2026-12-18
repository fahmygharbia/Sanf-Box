using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Building;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Refresh;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Suppliers;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The catalogue against a real engine: an offer with its revisions and tiers survives a round trip, a product's
/// identity is unique inside its account, and - the part that matters most - a child row is unreadable from another
/// account when it is reached through its root. A revision and a tier are owned by their parent, so the test is what
/// proves no read path skips the root.
/// </summary>
public abstract class CatalogueDatabaseTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// The clock every read in this file is computed against. The fixture stamps its offers at a fixed instant, so the state of
    /// a field has to be computed from a fixed "now" as well: reading the system clock made "fresh" true only until 24 hours
    /// after a date typed into this file, which turned this suite red on a day nothing in the product had changed. A test that
    /// is true only until a date is not a test.
    /// </summary>
    private sealed class Clock(DateTimeOffset at) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => at;
    }

    /// <summary>An hour after the data was stamped: well inside the fresh window, and the same hour on every run.</summary>
    private static TimeProvider Fixed() => new Clock(Now.AddHours(1));

    private const string Account = "account-a";
    private const string Other = "account-b";

    private EfOfferStore Store() => new(Context, Fixed(), new EfOfferFieldFreshness(Context, FreshnessPolicy.Default, Fixed()));

    private static SupplierOffer Offer(params OfferPriceRevision[] revisions) =>
        new(
            "offer-1",
            Account,
            "supplier-1",
            "SKU-77",
            "red",
            "carton of 12",
            12,
            12,
            StockState.Known,
            5,
            revisions,
            Now.AddDays(-1),
            FieldSource.Text);

    private static OfferPriceRevision Revision() =>
        new(
            "revision-1",
            [
                new PriceTier(PriceKind.Unit, new Money(12m, "EGP"), saleUnit: "piece"),
                new PriceTier(PriceKind.Volume, new Money(10m, "EGP"), minimumQuantity: 12, maximumQuantity: 47),
                new PriceTier(PriceKind.Unknown, new Money(9m, null)),
            ],
            Now,
            Now,
            FieldSource.Text,
            "https://shop.example/post/1");

    [Fact]
    public async Task ABatchThatFailsHalfWayLeavesNoProductsBehind()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();

        // The second item belongs to another account, which the store refuses. The first one must not survive it: a
        // batch that fails half way through would otherwise leave products nobody can price.
        var batch = new List<ProductWithOffer>
        {
            new(
                new CatalogueProduct("product-1", Account, "manual:sku-1", "شامبو", false, null, "عناية", [], Now),
                Offer(Revision()),
                []),
            new(
                new CatalogueProduct("product-2", Other, "manual:sku-2", "بلسم", false, null, "عناية", [], Now),
                new SupplierOffer("offer-2", Other, "supplier-1", "SKU-2", null, "piece", null, 1, StockState.Unknown, null, []),
                []),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveBatchAsync(Account, batch, cancellationToken));

        Assert.Empty(await store.ListProductsAsync(Account, cancellationToken));
        Assert.Empty(await store.ListOffersAsync(Account, cancellationToken));
    }

    [Fact]
    public async Task AnOfferRoundTripsWithItsRevisionsAndTiers()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();
        await store.SaveOfferAsync(Offer(Revision()), cancellationToken);

        var found = await store.FindOfferAsync(Account, "offer-1", cancellationToken);

        Assert.NotNull(found);
        Assert.Equal("SKU-77", found!.SourceSku);
        Assert.Equal(12, found.UnitsPerCarton);
        Assert.Equal(StockState.Known, found.StockState);
        Assert.Equal(5, found.StockQuantity);
        var revision = Assert.Single(found.Prices);
        Assert.Equal("revision-1", revision.RevisionId);
        Assert.Equal(3, revision.Tiers.Count);
        Assert.Contains(revision.Tiers, tier => tier.Kind == PriceKind.Unit && tier.Price.Amount == 12m && tier.Price.Currency == "EGP");
        Assert.Contains(revision.Tiers, tier => tier.Kind == PriceKind.Volume && tier.MaximumQuantity == 47);
        // A price the source printed without a currency comes back with none, not with a guess.
        Assert.Contains(revision.Tiers, tier => tier.Kind == PriceKind.Unknown && tier.Price.Currency is null && !tier.Price.IsKnown);
    }

    [Fact]
    public async Task AnOffersFieldsAreFreshUnderTheIdTheOffersApiHandsBack()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var freshness = new EfOfferFieldFreshness(Context, FreshnessPolicy.Default, Fixed());
        var store = new EfOfferStore(Context, Fixed(), freshness);

        await store.SaveOfferAsync(Offer(Revision()), cancellationToken).ConfigureAwait(true);

        // The id the reader is given is the one the offers API hands back, not a second identity the writer invented:
        // a row keyed by anything else is a row no screen can reach.
        var found = await store.FindOfferAsync(Account, "offer-1", cancellationToken).ConfigureAwait(true);
        Assert.NotNull(found);

        var states = await freshness.ReadAsync(found!.OfferId, cancellationToken).ConfigureAwait(true);
        var fields = states.Select(state => state.Field).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("price", fields);
        Assert.Contains("minimumOrder", fields);
        Assert.Contains("carton", fields);
        Assert.Contains("stock", fields);
        Assert.Contains("tier", fields);
        Assert.All(states, state => Assert.Equal(FreshnessState.Fresh, state.State));

        // Another account reaches neither the offer nor, therefore, its freshness: the route can only answer 404.
        Assert.Null(await store.FindOfferAsync(Other, "offer-1", cancellationToken).ConfigureAwait(true));
    }

    [Fact]
    public async Task APriceRevisionDoesNotUnreadTheMinimumOrder()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var freshness = new EfOfferFieldFreshness(Context, FreshnessPolicy.Default, Fixed());
        var store = new EfOfferStore(Context, Fixed(), freshness);

        await store.SaveOfferAsync(Offer(Revision()), cancellationToken).ConfigureAwait(true);
        Assert.Contains(
            await freshness.ReadAsync("offer-1", cancellationToken).ConfigureAwait(true),
            state => state.Field == "minimumOrder" && state.ObservedAt is not null);

        // What POST /api/catalogue/offers/{id}/prices does: read the stored offer back, append a revision, save it again. If
        // the source were not on the row, the rebuilt offer would carry None and overwrite the reading with a null one.
        var stored = await store.FindOfferAsync(Account, "offer-1", cancellationToken).ConfigureAwait(true);
        Assert.NotNull(stored);
        Assert.Equal(FieldSource.Text, stored!.MinimumOrderSource);

        var appended = new OfferPriceRevision("revision-2", [new PriceTier(PriceKind.Unit, new Money(13m, "EGP"))], Now, Now, FieldSource.Text, "https://shop.example/post/2");
        var rebuilt = new SupplierOffer(
            stored.OfferId,
            stored.AccountId,
            stored.SupplierId,
            stored.SourceSku,
            stored.VariantName,
            stored.SaleUnit,
            stored.UnitsPerCarton,
            stored.MinimumOrderQuantity,
            stored.StockState,
            stored.StockQuantity,
            [.. stored.Prices, appended],
            stored.SourceUpdatedAt,
            stored.MinimumOrderSource);

        await store.SaveOfferAsync(rebuilt, cancellationToken).ConfigureAwait(true);

        Assert.Contains(
            await freshness.ReadAsync("offer-1", cancellationToken).ConfigureAwait(true),
            state => state.Field == "minimumOrder" && state.ObservedAt is not null);
    }

    [Fact]
    public async Task AFieldTheOfferDoesNotStateIsUnknownRatherThanStale()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var freshness = new EfOfferFieldFreshness(Context, FreshnessPolicy.Default, Fixed());
        var store = new EfOfferStore(Context, Fixed(), freshness);

        // Nothing to price, no carton, no stock figure: recording a reading for those would be inventing one.
        var bare = new SupplierOffer("offer-2", Account, "supplier-1", "SKU-9", null, null, null, 1, StockState.Unknown, null, []);
        await store.SaveOfferAsync(bare, cancellationToken).ConfigureAwait(true);

        var states = await freshness.ReadAsync("offer-2", cancellationToken).ConfigureAwait(true);
        var byField = states.ToDictionary(state => state.Field, state => state.State, StringComparer.Ordinal);

        Assert.Equal(FreshnessState.Unknown, byField["minimumOrder"]);
        Assert.Equal(FreshnessState.Unknown, byField["price"]);
        Assert.Equal(FreshnessState.Unknown, byField["carton"]);
        Assert.Equal(FreshnessState.Unknown, byField["stock"]);
        Assert.Equal(FreshnessState.Unknown, byField["tier"]);
    }

    [Fact]
    public async Task SavingTheSameOfferTwiceDoesNotDuplicateItsRevisions()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();
        await store.SaveOfferAsync(Offer(Revision()), cancellationToken);
        await store.SaveOfferAsync(Offer(Revision()), cancellationToken);

        await using var context = Context();
        Assert.Equal(1, await context.OfferPriceRevisions.CountAsync(cancellationToken));
        Assert.Equal(3, await context.OfferPriceTiers.CountAsync(cancellationToken));
    }

    [Fact]
    public async Task AProductIdentityIsUniqueWithinAnAccount()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();
        await store.SaveProductAsync(new CatalogueProduct("product-1", Account, "identity-1", "شاحن", false, "إلكترونيات", null, ["أحمر"], Now), cancellationToken);

        var found = await store.FindProductAsync(Account, "product-1", cancellationToken);
        Assert.NotNull(found);
        Assert.Equal("إلكترونيات", found!.SourceCategory);
        Assert.Null(found.ApprovedCategory);
        Assert.Equal(["أحمر"], found.VariantNames);

        await using var context = Context();
        context.CatalogueProducts.Add(new CatalogueProductRow
        {
            Id = "product-2",
            AccountId = Account,
            IdentityKey = "identity-1",
            FirstObservedAt = Now,
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(cancellationToken));
    }

    [Fact]
    public async Task AnotherAccountCannotReadAnOfferThroughItsId()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();
        await store.SaveOfferAsync(Offer(Revision()), cancellationToken);

        Assert.Null(await store.FindOfferAsync(Other, "offer-1", cancellationToken));
        Assert.Empty(await store.ListOffersAsync(Other, cancellationToken));
        Assert.Single(await store.ListOffersAsync(Account, cancellationToken));
    }

    [Fact]
    public async Task ARevisionIsUnreadableThroughAForeignRoot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();
        await store.SaveOfferAsync(Offer(Revision()), cancellationToken);

        Assert.Single(await store.RevisionsAsync(Account, "offer-1", cancellationToken));
        Assert.Empty(await store.RevisionsAsync(Other, "offer-1", cancellationToken));
    }

    [Fact]
    public async Task ATierIsUnreadableThroughAForeignRevision()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();
        await store.SaveOfferAsync(Offer(Revision()), cancellationToken);

        // The revision id is real and known. It is still not a permission: the tier is reached through the offer.
        Assert.Equal(3, (await store.TiersAsync(Account, "revision-1", cancellationToken)).Count);
        Assert.Empty(await store.TiersAsync(Other, "revision-1", cancellationToken));
    }

    [Fact]
    public async Task EvidenceIsScopedToItsAccountAndCarriesItsExcerpt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();
        await store.SaveOfferAsync(Offer(Revision()), cancellationToken);
        await store.AddEvidenceAsync(
            Account,
            "offer-1",
            null,
            new FieldEvidence("price", "12", FieldSource.Text, excerpt: "١٢ جنيه للقطعة", observedAt: Now),
            cancellationToken);

        var mine = await store.EvidenceAsync(Account, "offer-1", null, cancellationToken);
        var theirs = await store.EvidenceAsync(Other, "offer-1", null, cancellationToken);

        var evidence = Assert.Single(mine);
        Assert.Equal("١٢ جنيه للقطعة", evidence.Excerpt);
        Assert.True(evidence.MayPublish);
        Assert.Empty(theirs);
    }

    /// <summary>
    /// The withdrawal comparison against what the cache actually stores. The rule it protects is the window: the pack cache is
    /// keyed by supplier and not by window, so a twenty-day reading after a forty-day one must not look as though everything
    /// older than twenty days was withdrawn - and a row that really did disappear from inside the window must still be caught.
    /// The dates and the window have to survive the row, which is the part only a real store can answer.
    /// </summary>
    [Fact]
    public async Task AShorterWindowAfterALongerOneIsNotAMassWithdrawal()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Assert.True(SanfBox.Domain.Channels.ChannelHandle.TryCreate("kidsworldstore", out var handle, out _));

        var files = new SanfBox.Infrastructure.Storage.PackFileStore(
            Path.Combine(Path.GetTempPath(), "sanf-withdrawn-" + Guid.NewGuid().ToString("N")));
        var cache = new EfPackCacheStore(Context, Fixed(), files);

        // A forty-day reading, stored the way a build stores it: the summary on the row, the bytes on disk.
        var wide = WithdrawalDocument(handle, days: 40, (6540, Now.AddDays(-2)), (6541, Now.AddDays(-3)), (6542, Now.AddDays(-30)));
        await cache.SaveAsync(
            new PackCacheEntry(
                "pack-wide",
                Account,
                SupplierKind.TelegramChannel,
                handle.Value,
                Signal: null,
                ProductCount: wide.Products.Count,
                ImageCount: 0,
                SummaryJson: System.Text.Json.JsonSerializer.Serialize(new { quality = QualitySummary.Of(wide) }),
                Docx: [],
                Pdf: [],
                BuiltAt: Now,
                DocxPath: files.Save([1], "docx"),
                PdfPath: files.Save([2], "pdf")),
            cancellationToken);

        var stored = await cache.FindAsync(SupplierKind.TelegramChannel, handle.Value, Account, cancellationToken);
        Assert.NotNull(stored);

        // Twenty days now: the row from thirty days ago was not asked for, so it is not a withdrawal.
        var narrow = WithdrawalDocument(handle, days: 20, (6540, Now.AddDays(-2)), (6541, Now.AddDays(-3)));
        Assert.Empty(WithdrawnRows.Between(stored!.SummaryJson, narrow));

        // A row that really disappeared from inside the window is one, and it is named.
        var missing = WithdrawalDocument(handle, days: 20, (6540, Now.AddDays(-2)));
        var withdrawn = WithdrawnRows.Between(stored.SummaryJson, missing);
        Assert.Equal([QualityQueue.RowKeyOf(narrow.Products[1])], withdrawn);
    }

    /// <summary>One product per post, so a row key names one row - which is what a real build produces.</summary>
    private static SanfBox.Domain.Catalogue.SanfBoxDocument WithdrawalDocument(
        SanfBox.Domain.Channels.ChannelHandle handle,
        int days,
        params (int Id, DateTimeOffset Published)[] posts)
    {
        var products = posts
            .Select((post, index) => new ProductEntry
            {
                Position = index + 1,
                Post = new SanfBox.Domain.Posts.ChannelPost(handle, post.Id, post.Published, "منتج", []),
                Name = "منتج " + post.Id,
                UnitPrice = new Money(100m, "EGP"),
                Status = DataStatus.Text,
            })
            .ToList();

        return new SanfBox.Domain.Catalogue.SanfBoxDocument(
            new SupplierIdentity(handle, "متجر", string.Empty, [], null, null),
            products,
            new PackStats { Products = products.Count, PostsRead = products.Count },
            SanfBox.Domain.Posts.ChannelPostWindow.LastDays(Now, days),
            Now,
            "EGP");
    }

    [Fact]
    public async Task AHiddenSuppliersOfferIsOutOfTheSearchAndOutOfItsCount()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();

        // Two suppliers, one offer each, neither linked to a product: that unlinked row is the one the count beside the results
        // is about, so hiding one of them has to move both the answer and the count.
        await store.SaveOfferAsync(At("offer-open", "supplier-open"), cancellationToken);
        await store.SaveOfferAsync(At("offer-hidden", "supplier-hidden"), cancellationToken);

        var exposed = await store.SearchAsync(Account, new OfferSearch { Cap = 50 }, cancellationToken);
        Assert.Equal(2, exposed.Rows.Count);
        Assert.Equal(2, exposed.Unlinked);

        await HideAsync("supplier-hidden", SupplierVisibility.Hidden, cancellationToken);

        var whileHidden = await store.SearchAsync(Account, new OfferSearch { Cap = 50 }, cancellationToken);
        Assert.Equal("supplier-open", Assert.Single(whileHidden.Rows).SupplierId);
        Assert.Equal(1, whileHidden.Unlinked);

        // Naming the hidden supplier does not get around it, which is the way a filter gets forgotten.
        var named = await store.SearchAsync(Account, new OfferSearch { Cap = 50, SupplierId = "supplier-hidden" }, cancellationToken);
        Assert.Empty(named.Rows);
        Assert.Equal(1, named.Unlinked);

        // Shown again, it is back: the rule is the visibility somebody recorded, not the supplier the directory happens to know.
        await HideAsync("supplier-hidden", SupplierVisibility.Visible, cancellationToken);

        var shown = await store.SearchAsync(Account, new OfferSearch { Cap = 50 }, cancellationToken);
        Assert.Equal(2, shown.Rows.Count);
        Assert.Equal(2, shown.Unlinked);
    }

    /// <summary>One offer of one supplier, stamped the way every offer in this file is.</summary>
    private static SupplierOffer At(string offerId, string supplierId) =>
        new(
            offerId,
            Account,
            supplierId,
            "SKU-" + offerId,
            null,
            "piece",
            null,
            1,
            StockState.Unknown,
            null,
            [],
            Now.AddDays(-1),
            FieldSource.Text);

    /// <summary>The recorded visibility of a supplier, written the way the directory writes it.</summary>
    private async Task HideAsync(string supplierId, SupplierVisibility visibility, CancellationToken cancellationToken)
    {
        await using var context = Context();

        var supplier = await context.Suppliers.FirstOrDefaultAsync(row => row.Id == supplierId, cancellationToken);
        if (supplier is null)
        {
            context.Suppliers.Add(new SanfBox.Infrastructure.Persistence.Supplier
            {
                Id = supplierId,
                Kind = SupplierKind.Website,
                Value = supplierId + ".example",
                Title = "مورد",
                CreatedAt = Now,
                CreatedBy = "owner@example.com",
            });
            await context.SaveChangesAsync(cancellationToken);
        }

        var profile = await context.SupplierProfiles.FirstOrDefaultAsync(row => row.SupplierId == supplierId, cancellationToken);
        if (profile is null)
        {
            context.SupplierProfiles.Add(new SupplierProfile { SupplierId = supplierId, Visibility = visibility, UpdatedAt = Now });
        }
        else
        {
            profile.Visibility = visibility;
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    [Fact]
    public async Task AnOfferCannotBeMovedToAnotherAccount()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();
        await store.SaveOfferAsync(Offer(Revision()), cancellationToken);

        var original = Offer(Revision());
        var stolen = new SupplierOffer(
            original.OfferId,
            Other,
            original.SupplierId,
            original.SourceSku,
            original.VariantName,
            original.SaleUnit,
            original.UnitsPerCarton,
            original.MinimumOrderQuantity,
            original.StockState,
            original.StockQuantity,
            original.Prices,
            original.SourceUpdatedAt);

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveOfferAsync(stolen, cancellationToken));
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerCatalogueTests : CatalogueDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresCatalogueTests : CatalogueDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
