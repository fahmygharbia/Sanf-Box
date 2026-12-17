using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Refresh;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// What the results query answers when an offer carries a product and when it does not, against the real store over the real
/// model, in memory. The live-database test failed on SQL Server and PostgreSQL at the same assertion at once, which is the
/// signature of a defect in the data rather than in an engine: the seed saved offers on their own, an offer saved on its own
/// carries no product id, and the name and category filters stand on that link. These two tests pin both halves of that,
/// and they run everywhere, so the reason cannot go quiet again.
/// </summary>
public sealed class OfferSearchOnTheRealModelTests
{
    private const string Account = "account-a";

    private sealed class SeedContext : SanfBoxDbContext
    {
        public SeedContext(DbContextOptions<SeedContext> options) : base(options)
        {
        }
    }

    /// <summary>
    /// The freshness writer is the one piece the in-memory provider cannot run: it records a field's state with a bulk update.
    /// It is not what these tests are about, so it answers empty and records nothing.
    /// </summary>
    private sealed class NoFreshness : IOfferFieldFreshness
    {
        public Task<IReadOnlyList<OfferFieldFreshness>> ReadAsync(string offerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OfferFieldFreshness>>([]);

        public Task RecordAsync(OfferFieldFreshness state, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static (EfOfferStore Store, DbContextOptions<SeedContext> Options) NewStore()
    {
        var options = new DbContextOptionsBuilder<SeedContext>()
            .UseInMemoryDatabase("offers-" + Guid.NewGuid().ToString("N"))
            .Options;

        var store = new EfOfferStore(() => new SeedContext(options), TimeProvider.System, new NoFreshness());

        return (store, options);
    }

    /// <summary>
    /// The seed the live-database tests use, run here so the reason they failed can be reproduced without a server: it links
    /// each offer to its product through the batch a build uses, and these tests assert that link and what it buys.
    /// </summary>
    [Fact]
    public async Task TheSharedSeedLinksEachOfferToItsProduct()
    {
        var (store, options) = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        await OfferSearchDatabaseTests.SeedAsync(store, cancellationToken);

        await using (var context = new SeedContext(options))
        {
            var offers = await context.Offers.AsNoTracking().ToListAsync(cancellationToken);
            Assert.Equal(3, offers.Count);
            Assert.All(offers, row => Assert.False(string.IsNullOrWhiteSpace(row.ProductId)));
        }

        var byName = await store.SearchAsync(OfferSearchDatabaseTests.Account, new OfferSearch { Name = "شامبو" }, cancellationToken);
        Assert.Equal("offer-1", Assert.Single(byName.Rows).OfferId);

        var byCategory = await store.SearchAsync(OfferSearchDatabaseTests.Account, new OfferSearch { Category = "ملابس" }, cancellationToken);
        Assert.Equal("offer-2", Assert.Single(byCategory.Rows).OfferId);
    }

    /// <summary>
    /// One product, one offer priced by one revision, written straight into the model. The store's own save path is not used
    /// here on purpose: it runs an update the in-memory provider does not support, and what is under test is the search.
    /// </summary>
    private static async Task SeedOneAsync(DbContextOptions<SeedContext> options, string? productId, CancellationToken cancellationToken)
    {
        await using var context = new SeedContext(options);

        context.CatalogueProducts.Add(new CatalogueProductRow
        {
            Id = "product-1",
            AccountId = Account,
            IdentityKey = "identity-1",
            Title = "شامبو",
            SourceCategory = "عناية",
            FirstObservedAt = DateTimeOffset.UtcNow.AddDays(-3),
        });

        context.Offers.Add(new OfferRow
        {
            Id = "offer-1",
            AccountId = Account,
            SupplierId = "supplier-1",
            ProductId = productId,
            SourceSku = "SKU-77",
            SaleUnit = "carton of 12",
            MinimumOrderQuantity = 12,
            StockState = SanfBox.Domain.Catalogue.StockState.Known,
            StockQuantity = 4,
        });

        context.OfferPriceRevisions.Add(new OfferPriceRevisionRow
        {
            Id = "revision-1",
            OfferId = "offer-1",
            EffectiveAt = DateTimeOffset.UtcNow.AddDays(-1),
            ObservedAt = DateTimeOffset.UtcNow.AddDays(-1),
            SourceReference = "https://shop-one.example/p/1",
        });

        context.OfferPriceTiers.Add(new OfferPriceTierRow
        {
            Id = "tier-1",
            RevisionId = "revision-1",
            Kind = SanfBox.Domain.Catalogue.PriceKind.Unit,
            Amount = 12m,
            Currency = "EGP",
            MinimumQuantity = 1,
        });

        await context.SaveChangesAsync(cancellationToken);
    }

    [Fact]
    public async Task AnOfferWithNoProductIsFoundUnfilteredAndANameFilterFindsNothing()
    {
        var (store, options) = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        await SeedOneAsync(options, productId: null, cancellationToken);

        var all = await store.SearchAsync(Account, new OfferSearch(), cancellationToken);
        Assert.Equal("offer-1", Assert.Single(all.Rows).OfferId);
        Assert.Null(Assert.Single(all.Rows).Title);

        // This is the answer that made the live test fail on both engines at once.
        var byName = await store.SearchAsync(Account, new OfferSearch { Name = "شامبو" }, cancellationToken);
        Assert.Empty(byName.Rows);

        // And the answer says how many rows the filters cannot see, so a person is never shown fewer rows than they have
        // without being told why.
        Assert.Equal(1, byName.Unlinked);
        Assert.Equal(1, all.Unlinked);

        var byCategory = await store.SearchAsync(Account, new OfferSearch { Category = "عناية" }, cancellationToken);
        Assert.Empty(byCategory.Rows);
    }

    [Fact]
    public async Task WithTheProductLinkTheNameAndCategoryFiltersFindTheRow()
    {
        var (store, options) = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        await SeedOneAsync(options, productId: "product-1", cancellationToken);

        var byName = await store.SearchAsync(Account, new OfferSearch { Name = "شامبو" }, cancellationToken);
        var row = Assert.Single(byName.Rows);
        Assert.Equal("offer-1", row.OfferId);
        Assert.Equal("شامبو", row.Title);
        Assert.Equal("عناية", row.Category);
        Assert.Equal("https://shop-one.example/p/1", row.SourceReference);
        Assert.NotNull(row.ReadAt);

        var byCategory = await store.SearchAsync(Account, new OfferSearch { Category = "عناية" }, cancellationToken);
        Assert.Equal("offer-1", Assert.Single(byCategory.Rows).OfferId);

        // Nothing is unlinked here, so the warning has nothing to say.
        Assert.Equal(0, byName.Unlinked);
    }
}
