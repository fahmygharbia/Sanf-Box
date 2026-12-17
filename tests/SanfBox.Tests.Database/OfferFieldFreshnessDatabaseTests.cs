using SanfBox.Application.Catalogue;
using SanfBox.Application.Refresh;
using SanfBox.Domain.Catalogue;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The field freshness side table against a real engine. The point of the table is time, so these tests are about time: a row
/// written as fresh does not stay fresh, the state is computed when the row is read from the timestamps and the clock, and a
/// field with no row is unknown rather than stale.
/// </summary>
public abstract class OfferFieldFreshnessDatabaseTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private EfOfferFieldFreshness Table() => new(Context, FreshnessPolicy.Default, new Clock());

    private static OfferFieldFreshness State(
        string field = "price",
        string offerId = "offer-1",
        DateTimeOffset? observedAt = null,
        DateTimeOffset? lastCheckedAt = null) =>
        new(offerId, field, lastCheckedAt ?? Now, observedAt ?? Now.AddMinutes(-5), FreshnessState.Fresh);

    [Fact]
    public async Task AFieldStateIsRecordedAndReadBack()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Table().RecordAsync(State(), cancellationToken);

        var read = Assert.Single(await Table().ReadAsync("offer-1", cancellationToken));
        Assert.Equal("price", read.Field);
        Assert.Equal(FreshnessState.Fresh, read.State);
        Assert.Equal(Now, read.LastCheckedAt);
        Assert.Equal(Now.AddMinutes(-5), read.ObservedAt);
    }

    /// <summary>
    /// The direction that must never fail: a row written while its reading was fresh does not stay fresh. The state comes from
    /// the observation and the clock, not from anything stored when the row was written.
    /// </summary>
    [Fact]
    public async Task ARowWrittenFreshIsStaleThenExpiredAsTimePasses()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Observed three days ago: past the day-long fresh window, inside the week-long stale one.
        await Table().RecordAsync(State(observedAt: Now.AddDays(-3)), cancellationToken);
        Assert.Equal(FreshnessState.Stale, Assert.Single(await Table().ReadAsync("offer-1", cancellationToken)).State);

        // Observed ten days ago: past both windows.
        await Table().RecordAsync(State(observedAt: Now.AddDays(-10)), cancellationToken);
        Assert.Equal(FreshnessState.Expired, Assert.Single(await Table().ReadAsync("offer-1", cancellationToken)).State);

        // A reading dated in the future is an age nobody can establish, which is expired rather than fresh.
        await Table().RecordAsync(State(observedAt: Now.AddHours(2)), cancellationToken);
        Assert.Equal(FreshnessState.Expired, Assert.Single(await Table().ReadAsync("offer-1", cancellationToken)).State);
    }

    /// <summary>A look that produced no value records the check and leaves the observation empty, so the field reads Unknown.</summary>
    [Fact]
    public async Task ALookWithNoValueIsUnknownRatherThanFresh()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Table().RecordAsync(new OfferFieldFreshness("offer-1", "stock", Now, null, FreshnessState.Unknown), cancellationToken);

        var read = Assert.Single(await Table().ReadAsync("offer-1", cancellationToken));
        Assert.Equal(FreshnessState.Unknown, read.State);
        Assert.Null(read.ObservedAt);
        Assert.Equal(Now, read.LastCheckedAt);
    }

    /// <summary>One row per offer and field: a second reading replaces the first rather than adding a row beside it.</summary>
    [Fact]
    public async Task ASecondReadingReplacesTheFirstOnTheSamePair()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Table().RecordAsync(State(), cancellationToken);
        await Table().RecordAsync(State(observedAt: Now.AddMinutes(-1)), cancellationToken);

        var read = Assert.Single(await Table().ReadAsync("offer-1", cancellationToken));
        Assert.Equal(Now.AddMinutes(-1), read.ObservedAt);

        await using var context = Context();
        Assert.Equal(1, await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .CountAsync(context.OfferFieldFreshness, cancellationToken));
    }

    /// <summary>A field with no row is unknown, and one offer's fields are never another's.</summary>
    [Fact]
    public async Task NoRowIsUnknownAndOffersDoNotShareRows()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Table().RecordAsync(State(field: "stock", offerId: "offer-1"), cancellationToken);
        await Table().RecordAsync(State(field: "price", offerId: "offer-2"), cancellationToken);

        Assert.Empty(await Table().ReadAsync("offer-3", cancellationToken));

        Assert.Equal("stock", Assert.Single(await Table().ReadAsync("offer-1", cancellationToken)).Field);
        Assert.Equal("price", Assert.Single(await Table().ReadAsync("offer-2", cancellationToken)).Field);
    }

    /// <summary>
    /// Two writers recording the same pair at once, with the interleaving forced: both are held between finding no row and
    /// inserting, so both really do insert and one really does hit the key. Without the hold, a save that finishes first lets
    /// the other take the existing-row path and the conflict is never exercised.
    /// </summary>
    [Fact]
    public async Task TwoConcurrentRecordsOfOnePairLeaveOneRow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var bothHaveLooked = new Barrier(2);

        Task Hold(CancellationToken _)
        {
            bothHaveLooked.SignalAndWait(TimeSpan.FromSeconds(10));
            return Task.CompletedTask;
        }

        var first = new EfOfferFieldFreshness(Context, FreshnessPolicy.Default, new Clock()) { AfterUpdateWithoutRow = Hold };
        var second = new EfOfferFieldFreshness(Context, FreshnessPolicy.Default, new Clock()) { AfterUpdateWithoutRow = Hold };

        await Task.WhenAll(
            first.RecordAsync(State(observedAt: Now.AddMinutes(-1)), cancellationToken),
            second.RecordAsync(State(observedAt: Now.AddMinutes(-2)), cancellationToken));

        Assert.Equal(1, first.Conflicts + second.Conflicts);

        await using var context = Context();
        Assert.Equal(1, await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .CountAsync(context.OfferFieldFreshness, cancellationToken));
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerOfferFieldFreshnessTests : OfferFieldFreshnessDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresOfferFieldFreshnessTests : OfferFieldFreshnessDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
