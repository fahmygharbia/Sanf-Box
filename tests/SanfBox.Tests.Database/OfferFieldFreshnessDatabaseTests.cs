using SanfBox.Application.Catalogue;
using SanfBox.Domain.Catalogue;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The field freshness side table against a real engine. What only a database can show: the pair of offer and field is the
/// key, so a later reading replaces an earlier one instead of sitting beside it, and an offer with no row reads as unknown
/// rather than as stale.
/// </summary>
public abstract class OfferFieldFreshnessDatabaseTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

    private EfOfferFieldFreshness Table() => new(Context);

    private static OfferFieldFreshness State(
        string field = "price",
        string offerId = "offer-1",
        DateTimeOffset? observedAt = null,
        FreshnessState state = FreshnessState.Fresh) =>
        new(offerId, field, Now, observedAt ?? Now.AddMinutes(-5), state);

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

    /// <summary>One row per offer and field: a second reading replaces the first rather than adding a row beside it.</summary>
    [Fact]
    public async Task ASecondReadingReplacesTheFirstOnTheSamePair()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Table().RecordAsync(State(), cancellationToken);
        await Table().RecordAsync(State(state: FreshnessState.Stale, observedAt: Now.AddMinutes(-1)), cancellationToken);

        var read = Assert.Single(await Table().ReadAsync("offer-1", cancellationToken));
        Assert.Equal(FreshnessState.Stale, read.State);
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

        var first = Assert.Single(await Table().ReadAsync("offer-1", cancellationToken));
        Assert.Equal("stock", first.Field);
        var second = Assert.Single(await Table().ReadAsync("offer-2", cancellationToken));
        Assert.Equal("price", second.Field);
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

