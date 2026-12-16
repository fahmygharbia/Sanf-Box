using SanfBox.Domain.Importing;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The import record against a real engine: a run is found by its digest, the same digest cannot become two runs for
/// one account, a commit records the count it wrote, and - the part that matters most - another account reaches
/// nothing of it, whether it asks by digest or by id.
/// </summary>
public abstract class ImportDatabaseTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 20, 0, 0, TimeSpan.Zero);

    private const string Account = "account-a";
    private const string Other = "account-b";

    private EfImportStore Store() => new(Context);

    private static ImportRun Run(string id, string digest, string account = Account) =>
        new(
            id,
            account,
            "supplier-1",
            ImportSource.Xlsx,
            "prices.xlsx",
            digest,
            1024,
            "folder/" + digest + ".bin",
            12,
            1,
            0,
            ImportRunState.Previewed,
            Now,
            null);

    [Fact]
    public async Task ARunIsFoundByItsDigestAndComesBackAsItWentIn()
    {
        var store = Store();
        await store.AddAsync(Run("import-1", new string('a', 64)), TestContext.Current.CancellationToken);

        var found = await store.FindByDigestAsync(Account, new string('a', 64), "supplier-1", TestContext.Current.CancellationToken);

        Assert.NotNull(found);
        Assert.Equal("import-1", found!.Id);
        Assert.Equal(ImportSource.Xlsx, found.Source);
        Assert.Equal(12, found.RowCount);
        Assert.Equal(ImportRunState.Previewed, found.State);
        Assert.Equal(Now, found.CreatedAt);
        Assert.Null(found.CommittedAt);
    }

    [Fact]
    public async Task TheSameBytesForTwoSuppliersAreTwoRunsAndEachIsFoundByItsOwnSupplier()
    {
        var store = Store();
        var digest = new string('e', 64);

        await store.AddAsync(Run("import-s1", digest), TestContext.Current.CancellationToken);
        await store.AddAsync(Run("import-s2", digest) with { SupplierId = "supplier-2" }, TestContext.Current.CancellationToken);

        Assert.Equal("import-s1", (await store.FindByDigestAsync(Account, digest, "supplier-1", TestContext.Current.CancellationToken))!.Id);
        Assert.Equal("import-s2", (await store.FindByDigestAsync(Account, digest, "supplier-2", TestContext.Current.CancellationToken))!.Id);
        Assert.Null(await store.FindByDigestAsync(Account, digest, "supplier-3", TestContext.Current.CancellationToken));
        Assert.Equal(2, (await store.ListAsync(Account, TestContext.Current.CancellationToken)).Count);
    }

    [Fact]
    public async Task TheSameDigestCannotBecomeTwoRunsForOneAccount()
    {
        var store = Store();
        await store.AddAsync(Run("import-1", new string('b', 64)), TestContext.Current.CancellationToken);

        // The unique key is what enforces it; the store is not expected to swallow it.
        await Assert.ThrowsAnyAsync<Exception>(() => store.AddAsync(Run("import-2", new string('b', 64)), TestContext.Current.CancellationToken));

        var all = await store.ListAsync(Account, TestContext.Current.CancellationToken);
        Assert.Single(all);
    }

    [Fact]
    public async Task TwoAccountsCanHoldTheSameDigestAndNeitherSeesTheOther()
    {
        var store = Store();
        var digest = new string('c', 64);
        await store.AddAsync(Run("import-a", digest), TestContext.Current.CancellationToken);
        await store.AddAsync(Run("import-b", digest, Other), TestContext.Current.CancellationToken);

        Assert.Equal("import-a", (await store.FindByDigestAsync(Account, digest, "supplier-1", TestContext.Current.CancellationToken))!.Id);
        Assert.Equal("import-b", (await store.FindByDigestAsync(Other, digest, "supplier-1", TestContext.Current.CancellationToken))!.Id);

        // By id, the other account's run is not there at all.
        Assert.Null(await store.FindAsync(Other, "import-a", TestContext.Current.CancellationToken));
        Assert.Single(await store.ListAsync(Account, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ACommitRecordsTheCountAndTheMomentAndCannotBeMadeFromAnotherAccount()
    {
        var store = Store();
        await store.AddAsync(Run("import-1", new string('d', 64)), TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.MarkCommittedAsync(Other, "import-1", 3, Now, TestContext.Current.CancellationToken));

        await store.MarkCommittedAsync(Account, "import-1", 3, Now.AddMinutes(5), TestContext.Current.CancellationToken);

        var found = await store.FindAsync(Account, "import-1", TestContext.Current.CancellationToken);
        Assert.NotNull(found);
        Assert.Equal(ImportRunState.Committed, found!.State);
        Assert.Equal(3, found.CommittedCount);
        Assert.Equal(Now.AddMinutes(5), found.CommittedAt);
    }
}

/// <summary>The same four tests on SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerImportDatabaseTests : ImportDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same four tests on PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresImportDatabaseTests : ImportDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
