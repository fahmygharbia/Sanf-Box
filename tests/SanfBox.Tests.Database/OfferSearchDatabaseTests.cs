using SanfBox.Application.Catalogue;
using SanfBox.Application.Refresh;
using SanfBox.Domain.Catalogue;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The results screen's query, against a real engine on both: the filters narrow in the database rather than in the browser, the
/// page cap answers honestly that there is more, the row carries where its numbers came from and when that reading was taken,
/// and another account's offers are never in the answer however the search is shaped.
/// </summary>
public abstract class OfferSearchDatabaseTests : LiveDatabaseTests
{
    internal static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    internal const string Account = "account-a";
    internal const string Other = "account-b";
    internal const string SourceOne = "https://shop-one.example/p/1";
    internal const string SourceTwo = "https://shop-two.example/p/2";

    private EfOfferStore Store() => new(Context, TimeProvider.System, new EfOfferFieldFreshness(Context, FreshnessPolicy.Default, TimeProvider.System));

    private static CatalogueProduct Product(string id, string account, string title, string category) =>
        new(id, account, "identity-" + id, title, false, category, null, [], Now.AddDays(-3));

    // No product id here on purpose: an offer does not name its product, the batch that saves the two together does. A
    // parameter that looked like it linked them is what let the seed look right while every name filter found nothing.
    private static SupplierOffer Offer(string id, string account, string supplier, string sku, decimal amount, DateTimeOffset observedAt, string source) =>
        new(
            id,
            account,
            supplier,
            sku,
            null,
            "carton of 12",
            12,
            12,
            StockState.Known,
            4,
            [
                new OfferPriceRevision(
                    "revision-" + id,
                    [new PriceTier(PriceKind.Unit, new Money(amount, "EGP"), saleUnit: "piece")],
                    observedAt,
                    observedAt,
                    FieldSource.Text,
                    source),
            ],
            Now.AddDays(-1),
            FieldSource.Text);

    /// <summary>
    /// Two offers of one account and one of another, seeded per test: every test starts from a schema the base class just
    /// created, so the seed is the only data that exists.
    /// </summary>
    /// <summary>
    /// Two offers of one account and one of another, seeded per test: every test starts from a schema the base class just
    /// created, so the seed is the only data that exists.
    ///
    /// The product and the offer that prices it go in through the batch a build uses, because that is what links them: an
    /// offer saved on its own carries no product, so a name or a category filter has nothing to narrow on and answers empty.
    /// That is exactly how the name filter came back empty on both engines at once.
    /// </summary>
    internal static async Task SeedAsync(IOfferStore store, CancellationToken cancellationToken)
    {
        await store.SaveBatchAsync(
            Account,
            [
                new ProductWithOffer(Product("product-1", Account, "شامبو", "عناية"), Offer("offer-1", Account, "supplier-1", "SKU-77", 12m, Now, SourceOne), []),
                new ProductWithOffer(Product("product-2", Account, "بلسم", "ملابس"), Offer("offer-2", Account, "supplier-2", "SKU-99", 50m, Now.AddDays(-1), SourceTwo), []),
            ],
            cancellationToken).ConfigureAwait(false);

        // Another account's offer, identical in supplier and SKU, so a filter that forgot the account would still find it.
        await store.SaveBatchAsync(
            Other,
            [new ProductWithOffer(Product("product-3", Other, "شامبو", "عناية"), Offer("offer-3", Other, "supplier-1", "SKU-77", 12m, Now, "https://elsewhere.example/p/3"), [])],
            cancellationToken).ConfigureAwait(false);
    }

    [Fact]
    public async Task EveryFilterNarrowsInTheDatabaseAndTheRowSaysWhereItCameFrom()
    {
        var store = Store();
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(store, cancellationToken);

        var all = await store.SearchAsync(Account, new OfferSearch(), cancellationToken);
        Assert.Equal(2, all.Rows.Count);
        Assert.False(all.More);

        var bySupplier = await store.SearchAsync(Account, new OfferSearch { SupplierId = "supplier-1" }, cancellationToken);
        Assert.Equal("offer-1", Assert.Single(bySupplier.Rows).OfferId);

        var bySku = await store.SearchAsync(Account, new OfferSearch { Sku = "SKU-9" }, cancellationToken);
        Assert.Equal("offer-2", Assert.Single(bySku.Rows).OfferId);

        var byName = await store.SearchAsync(Account, new OfferSearch { Name = "شامبو" }, cancellationToken);
        Assert.Equal("offer-1", Assert.Single(byName.Rows).OfferId);

        var byCategory = await store.SearchAsync(Account, new OfferSearch { Category = "ملابس" }, cancellationToken);
        Assert.Equal("offer-2", Assert.Single(byCategory.Rows).OfferId);

        var byUnit = await store.SearchAsync(Account, new OfferSearch { Unit = "carton" }, cancellationToken);
        Assert.Equal(2, byUnit.Rows.Count);

        var byPrice = await store.SearchAsync(Account, new OfferSearch { MinPrice = 40m, MaxPrice = 60m }, cancellationToken);
        Assert.Equal("offer-2", Assert.Single(byPrice.Rows).OfferId);

        // Where the numbers came from, and when: the two facts the row may never lose.
        var row = Assert.Single(bySupplier.Rows);
        Assert.Equal(SourceOne, row.SourceReference);
        Assert.Equal(Now, row.ReadAt);
        Assert.Equal(12m, row.Price);
        Assert.Equal("EGP", row.Currency);
        Assert.Equal("شامبو", row.Title);
        Assert.Equal("عناية", row.Category);
    }

    [Fact]
    public async Task AnotherAccountsOffersAreNeverInTheAnswer()
    {
        var store = Store();
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(store, cancellationToken);

        var mine = await store.SearchAsync(Account, new OfferSearch { Cap = OfferSearch.MaxCap }, cancellationToken);
        Assert.DoesNotContain(mine.Rows, row => row.OfferId == "offer-3");
        Assert.DoesNotContain(mine.Rows, row => row.SupplierId == "supplier-1" && row.OfferId != "offer-1");

        var theirs = await store.SearchAsync(Other, new OfferSearch(), cancellationToken);
        var only = Assert.Single(theirs.Rows);
        Assert.Equal("offer-3", only.OfferId);
        Assert.Equal("https://elsewhere.example/p/3", only.SourceReference);
    }

    [Fact]
    public async Task TheCapSaysThereIsMoreRatherThanLookingComplete()
    {
        var store = Store();
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(store, cancellationToken);

        var page = await store.SearchAsync(Account, new OfferSearch { Cap = 1 }, cancellationToken);

        Assert.Single(page.Rows);
        Assert.True(page.More, "two offers matched and one was returned, so the answer has to say there is more");
        Assert.Equal(1, page.Cap);
    }

    [Fact]
    public async Task AComparisonIsThePickedRowsInTheirOrderAndOnlyThisAccounts()
    {
        var store = Store();
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedAsync(store, cancellationToken);

        // Picked in this order, so the answer comes back in it: a column that moves is a column the person has to find again.
        var rows = await store.CompareAsync(Account, ["offer-2", "offer-1"], cancellationToken);
        Assert.Equal(["offer-2", "offer-1"], rows.Select(row => row.OfferId));

        // The compared row is the results row, field for field: the two can never disagree about what a price comes with.
        var searched = await store.SearchAsync(Account, new OfferSearch { Sku = "SKU-77" }, cancellationToken);
        var searchedRow = Assert.Single(searched.Rows);
        var comparedRow = Assert.Single(await store.CompareAsync(Account, ["offer-1"], cancellationToken));
        Assert.Equal(searchedRow, comparedRow);
        Assert.Equal(SourceOne, comparedRow.SourceReference);
        Assert.Equal(Now, comparedRow.ReadAt);
        Assert.False(string.IsNullOrWhiteSpace(comparedRow.SaleUnit));

        // Another account's offer, asked for by its own id: it is not in the answer, and nothing says why.
        var mixed = await store.CompareAsync(Account, ["offer-1", "offer-3"], cancellationToken);
        Assert.Equal("offer-1", Assert.Single(mixed).OfferId);

        // And the same id from its own account is found, so the exclusion above is the account's doing and not a bad id.
        Assert.Equal("offer-3", Assert.Single(await store.CompareAsync(Other, ["offer-3"], cancellationToken)).OfferId);
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerOfferSearchTests : OfferSearchDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresOfferSearchTests : OfferSearchDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
