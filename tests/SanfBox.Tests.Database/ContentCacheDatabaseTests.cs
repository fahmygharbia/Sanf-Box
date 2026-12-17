using SanfBox.Domain.Catalogue;
using SanfBox.Application.Jobs;
using SanfBox.Application.Refresh;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The structured cache against a real engine. What only a database can show: one row per key under a replacement, an
/// account's entries removed without touching another's, cleanup that takes only what is past its cutoff, and freshness
/// decided from when the source was read rather than when the row was written.
/// </summary>
public abstract class ContentCacheDatabaseTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

    /// <summary>The day the ceiling is counted from, as <c>RefreshRun</c> derives it: UTC, not the host's local midnight.</summary>
    private static DateTimeOffset StartOfDay() => new(Now.UtcDateTime.Date, TimeSpan.Zero);

    private EfContentCache Cache() => new(Context);

    private static CachedEntry Entry(
        string account = "account-1",
        string source = "jokergomla",
        string payload = "{\"products\":[]}",
        DateTimeOffset? observedAt = null,
        CacheKind kind = CacheKind.Observations) =>
        new(
            CacheKey.For(source, account, "pack", "v1", "30d", "local", kind),
            kind,
            source,
            account,
            payload,
            observedAt ?? Now,
            Now);

    [Fact]
    public async Task AnEntryIsFoundByItsKeyAndAReplacementDoesNotAddASecondRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var entry = Entry();

        await Cache().SaveAsync(entry, cancellationToken);
        var found = await Cache().FindAsync(entry.Id, cancellationToken);

        Assert.NotNull(found);
        Assert.Equal(entry.Payload, found!.Payload);
        Assert.Equal(CacheKind.Observations, found.Kind);

        await Cache().SaveAsync(Entry(payload: "{\"products\":[1]}"), cancellationToken);
        var replaced = await Cache().FindAsync(entry.Id, cancellationToken);

        Assert.Equal("{\"products\":[1]}", replaced!.Payload);
        await using var context = Context();
        Assert.Equal(1, await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(context.ContentCache, cancellationToken));
    }

    /// <summary>
    /// Two writers reaching one key at the same moment, with the interleaving forced: both are held between finding no row
    /// and inserting, so both really do try to insert and one of them really does hit the unique key. Without the hold, a
    /// save that finishes first lets the other take the existing-row path and the conflict is never exercised. This needs a
    /// real engine: an in-memory fake cannot produce the constraint violation.
    /// </summary>
    [Fact]
    public async Task TwoConcurrentSavesOfOneKeyLeaveOneRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var bothHaveLooked = new Barrier(2);

        Task Hold(CancellationToken _)
        {
            bothHaveLooked.SignalAndWait(TimeSpan.FromSeconds(10));
            return Task.CompletedTask;
        }

        var first = new EfContentCache(Context) { AfterUpdateWithoutRow = Hold };
        var second = new EfContentCache(Context) { AfterUpdateWithoutRow = Hold };

        await Task.WhenAll(
            first.SaveAsync(Entry(payload: "{\"products\":[1]}"), cancellationToken),
            second.SaveAsync(Entry(payload: "{\"products\":[2]}"), cancellationToken));

        // Both had seen no row before either inserted, so exactly one insert won and the other took the conflict path.
        Assert.Equal(1, first.Conflicts + second.Conflicts);

        await using var context = Context();
        var rows = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .ToListAsync(context.ContentCache, cancellationToken);

        Assert.Single(rows);
        Assert.Contains(rows[0].Payload, new[] { "{\"products\":[1]}", "{\"products\":[2]}" });

        // A later save still wins, so the surviving row is the latest reading rather than whichever write arrived first.
        await new EfContentCache(Context).SaveAsync(Entry(payload: "{\"products\":[3]}"), cancellationToken);

        var latest = await Cache().FindAsync(Entry().Id, cancellationToken);
        Assert.Equal("{\"products\":[3]}", latest!.Payload);

        await using var after = Context();
        Assert.Equal(1, await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .CountAsync(after.ContentCache, cancellationToken));
    }

    /// <summary>
    /// The kind is part of the key, so an observation and a media file for the same source and account are two rows and both
    /// survive. Without it the second save would replace the first, which is exactly what keeping the kinds apart prevents.
    /// </summary>
    [Fact]
    public async Task AnObservationAndAMediaEntryUnderTheSameSourceFieldsAreTwoRowsThatBothSurvive()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var observations = Entry(payload: "{\"products\":[]}");
        var media = Entry(kind: CacheKind.Media, payload: string.Empty) with { ArtifactPath = "/files/photo.jpg" };

        Assert.NotEqual(observations.Id, media.Id);

        await Cache().SaveAsync(observations, cancellationToken);
        await Cache().SaveAsync(media, cancellationToken);

        Assert.Equal("{\"products\":[]}", (await Cache().FindAsync(observations.Id, cancellationToken))!.Payload);
        Assert.Equal("/files/photo.jpg", (await Cache().FindAsync(media.Id, cancellationToken))!.ArtifactPath);

        await using var context = Context();
        Assert.Equal(2, await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(context.ContentCache, cancellationToken));
    }

    [Fact]
    public async Task OneAccountsEntriesAreNeverFoundUnderAnotherAccountsKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var mine = Entry(account: "account-1");
        var theirs = Entry(account: "account-2");

        await Cache().SaveAsync(mine, cancellationToken);

        Assert.NotEqual(mine.Id, theirs.Id);
        Assert.Null(await Cache().FindAsync(theirs.Id, cancellationToken));
    }

    /// <summary>
    /// The day's refresh count is read from the cache rather than kept in a second tally: this is that count.
    /// </summary>
    [Fact]
    public async Task CountingTodaysReadingsIsWhatTheDailyCeilingIsMeasuredFrom()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Both readings are inside the day the cutoff starts, and close to the clock, so this test is about which kinds are
        // counted rather than about where the day boundary falls.
        await Cache().SaveAsync(Entry(observedAt: Now.AddMinutes(-30), payload: "a"), cancellationToken);
        await Cache().SaveAsync(Entry(account: "account-2", source: "other", observedAt: Now.AddMinutes(-45), payload: "b"), cancellationToken);
        await Cache().SaveAsync(Entry(source: "yesterday", observedAt: Now.AddDays(-2), payload: "c"), cancellationToken);
        // A media entry is not a read of a source. It sits inside the retention window and outside today, so the three-day
        // count below is what proves it is not counted: four rows are in that window, and the answer is three.
        await Cache().SaveAsync(Entry(kind: CacheKind.Media, source: "photo", observedAt: Now.AddDays(-1), payload: "d"), cancellationToken);

        Assert.Equal(2, await Cache().CountObservedSinceAsync(StartOfDay(), cancellationToken));
        Assert.Equal(3, await Cache().CountObservedSinceAsync(Now.AddDays(-3), cancellationToken));
        Assert.Equal(0, await Cache().CountObservedSinceAsync(Now.AddDays(1), cancellationToken));
    }

    [Fact]
    public async Task CleanupTakesOnlyWhatIsPastTheCutoff()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Cache().SaveAsync(Entry(observedAt: Now.AddDays(-30), payload: "old"), cancellationToken);
        await Cache().SaveAsync(Entry(account: "account-2", observedAt: Now.AddDays(-1), payload: "recent"), cancellationToken);

        var removed = await Cache().DeleteOlderThanAsync(Now.AddDays(-7), cancellationToken);

        Assert.Equal(1, removed);
        await using var context = Context();
        Assert.Equal(1, await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(context.ContentCache, cancellationToken));
    }

    [Fact]
    public async Task RevokingAnAccountRemovesItsEntriesAndNobodyElses()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Cache().SaveAsync(Entry(account: "account-1"), cancellationToken);
        await Cache().SaveAsync(Entry(account: "account-1", source: "other-shop"), cancellationToken);
        await Cache().SaveAsync(Entry(account: "account-2"), cancellationToken);

        var removed = await Cache().DeleteForAccountAsync("account-1", cancellationToken);

        Assert.Equal(2, removed);
        await using var context = Context();
        Assert.Equal(1, await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.CountAsync(context.ContentCache, cancellationToken));
        Assert.NotNull(await Cache().FindAsync(Entry(account: "account-2").Id, cancellationToken));
    }

    /// <summary>
    /// Freshness is a question about the source, so a row written today from a reading a week old is stale, not fresh.
    /// </summary>
    [Fact]
    public async Task FreshnessIsDecidedFromWhenTheSourceWasReadNotWhenTheRowWasWritten()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var entry = Entry(observedAt: Now.AddDays(-3));

        await Cache().SaveAsync(entry, cancellationToken);
        var found = await Cache().FindAsync(entry.Id, cancellationToken);

        Assert.Equal(Now, found!.StoredAt);
        Assert.Equal(FreshnessState.Stale, FreshnessPolicy.Default.Of(found.ObservedAt, Now));
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerContentCacheTests : ContentCacheDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresContentCacheTests : ContentCacheDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
