using Microsoft.EntityFrameworkCore;
using SanfBox.Domain.Packaging;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// Package drafts against a real engine on both. What only a database can show: the version is counted per account and per
/// supplier and goes up by one, so a package that was sent can always be pointed at by the number it carried; one account never
/// reaches another's draft, which is answered as not found rather than refused; and the formats come back in the order the
/// product lists them, read whole from the row.
/// </summary>
public abstract class PackageDraftDatabaseTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// A clock that moves a second per reading, so drafts made in one test are ordered the way they were written rather than
    /// tied on one instant. The dates are fixed: a test that only holds until some future date is not a test.
    /// </summary>
    private sealed class SteppingClock(DateTimeOffset start) : TimeProvider
    {
        private int _readings;

        public override DateTimeOffset GetUtcNow() => start.AddSeconds(_readings++);
    }

    private EfPackageDrafts Store() => new(Context, new SteppingClock(Start));

    private static readonly string[] PdfOnly = ["pdf"];
    private static readonly string[] PdfAndExcel = ["pdf", "xlsx"];

    [Fact]
    public async Task TheFirstDraftForASupplierIsVersionOneAndTheNextIsTwo()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var first = await Store().CreateAsync("account-1", "supplier-1", PdfOnly, rowCap: null, cancellationToken);
        var second = await Store().CreateAsync("account-1", "supplier-1", PdfAndExcel, rowCap: 500, cancellationToken);

        Assert.Equal(1, first.Version);
        Assert.Equal(2, second.Version);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(Start, first.CreatedAt);
    }

    [Fact]
    public async Task TheVersionIsCountedPerSupplierAndNotPerAccount()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();

        await store.CreateAsync("account-1", "supplier-1", PdfOnly, rowCap: null, cancellationToken);
        var otherSupplier = await store.CreateAsync("account-1", "supplier-2", PdfOnly, rowCap: null, cancellationToken);
        var otherAccount = await store.CreateAsync("account-2", "supplier-1", PdfOnly, rowCap: null, cancellationToken);

        Assert.Equal(1, otherSupplier.Version);
        Assert.Equal(1, otherAccount.Version);
    }

    [Fact]
    public async Task TheVersionIsCountedPerAccountSoOneAccountsDraftDoesNotAdvanceAnothers()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();

        await store.CreateAsync("account-1", "supplier-1", PdfOnly, rowCap: null, cancellationToken);
        await store.CreateAsync("account-1", "supplier-1", PdfOnly, rowCap: null, cancellationToken);
        var secondAccount = await store.CreateAsync("account-2", "supplier-1", PdfOnly, rowCap: null, cancellationToken);

        Assert.Equal(1, secondAccount.Version);
    }

    [Fact]
    public async Task ADraftForEverySupplierIsVersionedOnItsOwnAndNotMixedWithOneSuppliersDrafts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();

        await store.CreateAsync("account-1", "supplier-1", PdfOnly, rowCap: null, cancellationToken);
        var everySupplier = await store.CreateAsync("account-1", supplierId: null, PdfOnly, rowCap: null, cancellationToken);
        var everySupplierAgain = await store.CreateAsync("account-1", supplierId: null, PdfOnly, rowCap: null, cancellationToken);

        Assert.Equal(1, everySupplier.Version);
        Assert.Equal(2, everySupplierAgain.Version);
        Assert.Null(everySupplier.SupplierId);
    }

    /// <summary>
    /// The hole the key column closed, stated where only a database can answer it: two rows with one account, one supplier key and
    /// one version. A nullable supplier column let this through on both engines - SQL Server's filtered index left the NULL rows
    /// out and Postgres treated them as distinct - so the every-supplier draft could be versioned twice. The second write is
    /// refused by the index, not by the store's read-then-write.
    /// </summary>
    [Fact]
    public async Task TwoDraftsCannotTakeTheSameVersionForTheEverySupplierPackage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await using (var first = Context())
        {
            first.PackageDrafts.Add(new PackageDraftRow
            {
                Id = "draft-a",
                AccountId = "account-1",
                SupplierId = null,
                SupplierKey = PackageSupplierKey.EverySupplier,
                Formats = "pdf",
                Version = 1,
                CreatedAt = Start,
            });
            await first.SaveChangesAsync(cancellationToken);
        }

        await using var second = Context();
        second.PackageDrafts.Add(new PackageDraftRow
        {
            Id = "draft-b",
            AccountId = "account-1",
            SupplierId = null,
            SupplierKey = PackageSupplierKey.EverySupplier,
            Formats = "pdf",
            Version = 1,
            CreatedAt = Start,
        });

        await Assert.ThrowsAnyAsync<DbUpdateException>(() => second.SaveChangesAsync(cancellationToken));
    }

    [Fact]
    public async Task AnotherAccountsDraftIsNotFoundRatherThanRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var mine = await Store().CreateAsync("account-1", "supplier-1", PdfOnly, rowCap: null, cancellationToken);

        Assert.Null(await Store().FindAsync("account-2", mine.Id, cancellationToken));
        Assert.NotNull(await Store().FindAsync("account-1", mine.Id, cancellationToken));
        Assert.Empty(await Store().ListAsync("account-2", cancellationToken));
    }

    [Fact]
    public async Task TheFormatsComeBackInTheProductsOrderAndTheRowCeilingWithThem()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();

        var made = await store.CreateAsync("account-1", "supplier-1", PdfAndExcel, rowCap: 500, cancellationToken);
        var found = await store.FindAsync("account-1", made.Id, cancellationToken);

        Assert.NotNull(found);
        Assert.Equal(PdfAndExcel, found!.Formats);
        Assert.Equal(500, found.RowCap);
        Assert.Equal(1, found.Version);
    }

    [Fact]
    public async Task ADraftWithNoCeilingOfItsOwnComesBackWithoutOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var made = await Store().CreateAsync("account-1", "supplier-1", PdfOnly, rowCap: null, cancellationToken);
        var found = await Store().FindAsync("account-1", made.Id, cancellationToken);

        Assert.Null(found!.RowCap);
    }

    [Fact]
    public async Task TheListHoldsOnlyThisAccountsDraftsNewestFirst()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = Store();

        var first = await store.CreateAsync("account-1", "supplier-1", PdfOnly, rowCap: null, cancellationToken);
        await store.CreateAsync("account-2", "supplier-1", PdfOnly, rowCap: null, cancellationToken);
        var second = await store.CreateAsync("account-1", "supplier-2", PdfOnly, rowCap: null, cancellationToken);

        var listed = await store.ListAsync("account-1", cancellationToken);

        Assert.Equal(new[] { second.Id, first.Id }, listed.Select(draft => draft.Id));
        Assert.All(listed, draft => Assert.Equal("account-1", draft.AccountId));
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerPackageDraftDatabaseTests : PackageDraftDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresPackageDraftDatabaseTests : PackageDraftDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
