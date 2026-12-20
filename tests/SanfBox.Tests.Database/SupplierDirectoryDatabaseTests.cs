using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Suppliers;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The checks that were BLOCKED while there was no database: that the tables create from empty, that the identity
/// index really refuses a second row, that a duplicate source is answered rather than duplicated, that hiding
/// removes a supplier from the list a build reads, that every change writes its row with its actor and reason, and
/// that a supplier with history cannot be deleted. Each one runs against a real engine; CI supplies both.
/// </summary>
public abstract class SupplierDirectoryDatabaseTests : LiveDatabaseTests
{
    private EfSupplierDirectory Directory() => new(Context, TimeProvider.System);

    private EfSupplierStore Store() => new(Context, TimeProvider.System);

    private async Task<string> NewSupplierAsync(string title)
    {
        var created = await Store().CreateAsync(
            SupplierKind.TelegramChannel,
            "@" + title,
            title,
            [],
            "owner@example.com",
            TestContext.Current.CancellationToken);

        return created.Id;
    }

    [Fact]
    public async Task EveryMigrationAppliesToAnEmptyDatabase()
    {
        await using var context = Context();

        var applied = await context.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken);
        var expected = context.Database.GetMigrations().Count();

        Assert.Equal(expected, applied.Count());
        Assert.True(await context.SupplierSources.AnyAsync(TestContext.Current.CancellationToken) == false);
        Assert.True(await context.SupplierAudits.AnyAsync(TestContext.Current.CancellationToken) == false);
    }

    [Fact]
    public async Task ADuplicateSourceIsAnsweredRatherThanDuplicated()
    {
        var id = await NewSupplierAsync("duplicate_shop");
        var directory = Directory();

        var first = await directory.AddSourceAsync(id, SourceKind.TelegramChannel, "@duplicate_shop", SourceStatus.Qualified, null, null, "owner@example.com", "found it", TestContext.Current.CancellationToken);
        var second = await directory.AddSourceAsync(id, SourceKind.TelegramChannel, "t.me/duplicate_shop", SourceStatus.Qualified, null, null, "owner@example.com", "found it again", TestContext.Current.CancellationToken);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first!.IdentityKey, second!.IdentityKey);

        await using var context = Context();
        var rows = await context.SupplierSources.CountAsync(row => row.SupplierId == id, TestContext.Current.CancellationToken);
        Assert.Equal(1, rows);
    }

    [Fact]
    public async Task AHandleTypedWithAnAtSignIsStoredWithoutItAndReadBackTheSameWay()
    {
        // The admin directory printed "@@tarek-wholesale" because the row kept the at-sign it was typed with while
        // the screen adds one back for the reader. The value is now written in its canonical form, and a row that
        // already holds the typed form answers the canonical one on the way out.
        var id = await NewSupplierAsync("typed_shop");
        var directory = Directory();

        var added = await directory.AddSourceAsync(id, SourceKind.TelegramChannel, "@typed_shop", SourceStatus.Qualified, null, null, "owner@example.com", "found it", TestContext.Current.CancellationToken);
        Assert.Equal("typed_shop", added!.Value);

        await using (var context = Context())
        {
            var stored = await context.SupplierSources.SingleAsync(row => row.SupplierId == id, TestContext.Current.CancellationToken);
            Assert.Equal("typed_shop", stored.Value);

            stored.Value = "@typed_shop";
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var listed = await directory.ListAsync(visibleOnly: false, TestContext.Current.CancellationToken);
        var source = listed.Single(entry => entry.SupplierId == id).Sources.Single();
        Assert.Equal("typed_shop", source.Value);
        Assert.Equal(added.IdentityKey, source.IdentityKey);
    }

    [Fact]
    public async Task ASourceStoredUnderTheOldKeyIsFoundRatherThanAddedAgain()
    {
        // A row written before values were canonicalised holds the form somebody typed, "@old_shop", and a key built from
        // it as typed. Adding the same channel today must answer that row rather than make a second one, and must leave the
        // row holding the value and key a lookup asks for now.
        var id = await NewSupplierAsync("old_shop");
        var legacyKey = "telegram:@old_shop";
        var canonicalKey = "telegram:old_shop";

        await using (var context = Context())
        {
            context.SupplierSources.Add(new SupplierSourceRow
            {
                Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                SupplierId = id,
                Kind = SourceKind.TelegramChannel,
                Value = "@old_shop",
                IdentityKey = legacyKey,
                Status = SourceStatus.Qualified,
                CreatedAt = DateTimeOffset.UtcNow,
            });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var directory = Directory();
        var added = await directory.AddSourceAsync(id, SourceKind.TelegramChannel, "@old_shop", SourceStatus.Qualified, null, null, "owner@example.com", "found it", TestContext.Current.CancellationToken);

        Assert.NotNull(added);
        Assert.Equal(canonicalKey, added!.IdentityKey);
        Assert.Equal("old_shop", added.Value);

        await using (var context = Context())
        {
            var rows = await context.SupplierSources.Where(row => row.SupplierId == id).ToListAsync(TestContext.Current.CancellationToken);
            Assert.Single(rows);
            Assert.Equal(canonicalKey, rows[0].IdentityKey);
        }

        var found = await directory.FindBySourceAsync(canonicalKey, TestContext.Current.CancellationToken);
        Assert.Equal(id, found!.SupplierId);
    }

    [Fact]
    public async Task ASourceStoredUnderTheOldKeyCanStillBeQualifiedOrDenied()
    {
        // The screen sends the key it is given, which is the canonical one; a row written under the older rule has to
        // answer to it or an admin cannot qualify a source that is already in the directory.
        var id = await NewSupplierAsync("old_status");
        await using (var context = Context())
        {
            context.SupplierSources.Add(new SupplierSourceRow
            {
                Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                SupplierId = id,
                Kind = SourceKind.TelegramChannel,
                Value = "@old_status",
                IdentityKey = "telegram:@old_status",
                Status = SourceStatus.Proposed,
                CreatedAt = DateTimeOffset.UtcNow,
            });
            await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var directory = Directory();
        var changed = await directory.SetSourceStatusAsync(id, "telegram:old_status", SourceStatus.Qualified, null, false, "admin@example.com", "checked the channel", TestContext.Current.CancellationToken);

        Assert.Equal(SourceChange.Changed, changed);
        await using (var context = Context())
        {
            var row = await context.SupplierSources.SingleAsync(source => source.SupplierId == id, TestContext.Current.CancellationToken);
            Assert.Equal(SourceStatus.Qualified, row.Status);
            Assert.Equal("telegram:old_status", row.IdentityKey);
        }
    }

    [Fact]
    public async Task AQualifiedSourceKeepsItsEndDateAndReadsAsExpiredAfterIt()
    {
        var id = await NewSupplierAsync("expiring_shop");
        var directory = Directory();
        // Deliberately tick-precise: the store cuts a moment to the precision the engine keeps, so what comes back is
        // equal to what the product meant rather than seven ticks short of it.
        var ends = DateTimeOffset.UtcNow.AddDays(30);
        var source = await directory.AddSourceAsync(id, SourceKind.TelegramChannel, "@expiring_shop", SourceStatus.Qualified, ends, null, "owner@example.com", "permission until the end of the month", TestContext.Current.CancellationToken);

        Assert.Equal(StoredMoment.Of(ends), source!.ExpiresAt);

        // The row carries the date; the answer at a moment comes from it, not from anything written down later.
        await using (var context = Context())
        {
            var row = await context.SupplierSources.SingleAsync(candidate => candidate.SupplierId == id, TestContext.Current.CancellationToken);
            Assert.Equal(StoredMoment.Of(ends), row.ExpiresAt);
            Assert.Equal(SourceStatus.Qualified, row.Status);
        }

        var read = await directory.FindBySourceAsync(source.IdentityKey, TestContext.Current.CancellationToken);
        var stored = Assert.Single(read!.Sources);
        Assert.Equal(SourceStatus.Qualified, stored.StateAt(ends.AddSeconds(-1)));
        Assert.Equal(SourceStatus.Expired, stored.StateAt(ends));
    }

    [Fact]
    public async Task ARevokedSourceIsOnlyBroughtBackByAReauthorisationAndTheTrailSaysWhich()
    {
        var id = await NewSupplierAsync("revoked_shop");
        var directory = Directory();
        var source = await directory.AddSourceAsync(id, SourceKind.TelegramChannel, "@revoked_shop", SourceStatus.Qualified, null, null, "owner@example.com", "found it", TestContext.Current.CancellationToken);

        var revoked = await directory.SetSourceStatusAsync(id, source!.IdentityKey, SourceStatus.Revoked, null, false, "admin@example.com", "the supplier withdrew permission", TestContext.Current.CancellationToken);
        Assert.Equal(SourceChange.Changed, revoked);

        // The ordinary admin move is refused, and the refusal writes nothing.
        var refused = await directory.SetSourceStatusAsync(id, source.IdentityKey, SourceStatus.Qualified, null, false, "admin@example.com", "put it back", TestContext.Current.CancellationToken);
        Assert.Equal(SourceChange.Refused, refused);

        await using (var context = Context())
        {
            var row = await context.SupplierSources.SingleAsync(candidate => candidate.SupplierId == id, TestContext.Current.CancellationToken);
            Assert.Equal(SourceStatus.Revoked, row.Status);
        }

        // Saying that it is a re-authorization is what makes it one, and the trail records it as that rather than as a
        // quiet return to qualified.
        var again = await directory.SetSourceStatusAsync(id, source.IdentityKey, SourceStatus.Qualified, null, true, "owner@example.com", "the supplier signed a new permission", TestContext.Current.CancellationToken);
        Assert.Equal(SourceChange.Changed, again);

        var trail = await directory.AuditAsync(id, TestContext.Current.CancellationToken);
        Assert.Contains(trail, entry => entry.Action == "source-revoked");
        Assert.Contains(trail, entry => entry.Action == "source-reauthorised");
        Assert.DoesNotContain(trail, entry => entry.Action == "source-qualified" && entry.Reason == "put it back");
    }

    [Fact]
    public async Task TheIdentityIndexRefusesASecondRowWithTheSameKey()
    {
        var id = await NewSupplierAsync("indexed_shop");
        var directory = Directory();
        var source = await directory.AddSourceAsync(id, SourceKind.Website, "https://indexed-shop.example", SourceStatus.Qualified, null, null, "owner@example.com", "found it", TestContext.Current.CancellationToken);

        await using var context = Context();
        context.SupplierSources.Add(new SupplierSourceRow
        {
            Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            SupplierId = id,
            Kind = SourceKind.Website,
            Value = "indexed-shop.example",
            IdentityKey = source!.IdentityKey,
            Status = SourceStatus.Qualified,
            CreatedAt = DateTimeOffset.UtcNow,
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AHiddenSupplierIsGoneFromTheVisibleList()
    {
        var id = await NewSupplierAsync("hidden_shop");
        var directory = Directory();
        await directory.SetVisibilityAsync(id, SupplierVisibility.Visible, "owner@example.com", "goes live", TestContext.Current.CancellationToken);

        Assert.Contains(await directory.ListAsync(visibleOnly: true, TestContext.Current.CancellationToken), entry => entry.SupplierId == id);

        await directory.SetVisibilityAsync(id, SupplierVisibility.Hidden, "owner@example.com", "pulled", TestContext.Current.CancellationToken);

        Assert.DoesNotContain(await directory.ListAsync(visibleOnly: true, TestContext.Current.CancellationToken), entry => entry.SupplierId == id);
        Assert.Contains(await directory.ListAsync(visibleOnly: false, TestContext.Current.CancellationToken), entry => entry.SupplierId == id);
    }

    [Fact]
    public async Task EveryChangeWritesItsRowWithItsActorAndReason()
    {
        var id = await NewSupplierAsync("audited_shop");
        var directory = Directory();

        var source = await directory.AddSourceAsync(id, SourceKind.TelegramChannel, "@audited_shop", SourceStatus.Proposed, null, "someone@example.com", "admin@example.com", "proposed by the merchant", TestContext.Current.CancellationToken);
        await directory.SetSourceStatusAsync(id, source!.IdentityKey, SourceStatus.Qualified, null, false, "admin@example.com", "checked the channel", TestContext.Current.CancellationToken);
        await directory.SetVisibilityAsync(id, SupplierVisibility.Hidden, "admin@example.com", "not for now", TestContext.Current.CancellationToken);

        var trail = await directory.AuditAsync(id, TestContext.Current.CancellationToken);

        Assert.Equal(3, trail.Count);
        Assert.All(trail, row => Assert.False(string.IsNullOrWhiteSpace(row.Actor)));
        Assert.All(trail, row => Assert.False(string.IsNullOrWhiteSpace(row.Reason)));
        // The product's own words: a source added, a status change, a supplier hidden. The first version of this
        // test looked for "visibility", which the product never writes, so it failed on both engines while the
        // rows were there. The expectation was wrong, not the trail.
        Assert.Contains(trail, row => row.Action == "source-added");
        Assert.Contains(trail, row => row.Action == "supplier-hidden");
    }

    [Fact]
    public async Task ASupplierWithHistoryCannotBeDeleted()
    {
        var id = await NewSupplierAsync("kept_shop");
        var directory = Directory();
        await directory.SetVisibilityAsync(id, SupplierVisibility.Visible, "owner@example.com", "goes live", TestContext.Current.CancellationToken);

        await Assert.ThrowsAsync<DbUpdateException>(() => Store().DeleteAsync(id, TestContext.Current.CancellationToken));

        await using var context = Context();
        Assert.Equal(1, await context.Suppliers.CountAsync(row => row.Id == id, TestContext.Current.CancellationToken));
        Assert.NotEmpty(await directory.AuditAsync(id, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ASupplierWithNoHistoryDeletes()
    {
        var id = await NewSupplierAsync("fresh_shop");

        Assert.True(await Store().DeleteAsync(id, TestContext.Current.CancellationToken));
    }
}

/// <summary>
/// The same checks against SQL Server. Both engines share one collection, so the two never reset the schema
/// at the same moment.
/// </summary>
[Collection("live-database")]
public sealed class SqlServerSupplierDirectoryTests : SupplierDirectoryDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresSupplierDirectoryTests : SupplierDirectoryDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}

/// <summary>
/// The guard: a CI run is supposed to have both databases, so a missing one fails here instead of quietly
/// skipping the project and reporting green.
/// </summary>
public sealed class LiveDatabaseIsAvailableTests
{
    [Fact]
    public void BothDatabasesAreConfiguredWhenThisRunRequiresThem()
    {
        if (!LiveDatabase.Required)
        {
            Assert.Skip("SANF_REQUIRE_LIVE_DB is not set, so a machine without a database is allowed to skip.");
        }

        Assert.False(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(LiveDatabase.SqlServerVariable)));
        Assert.False(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(LiveDatabase.PostgresVariable)));
    }
}
