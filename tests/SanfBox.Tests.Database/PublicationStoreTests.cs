using SanfBox.Domain.Publishing;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// Published packages against a real engine on both. What only a database can show: the payload comes back exactly as it was
/// published rather than rebuilt, a link belongs to the account that published it, withdrawing it keeps the first moment, and a
/// withdrawal by the wrong account changes nothing.
/// </summary>
public abstract class PublicationStoreTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Published = new(2026, 12, 17, 18, 0, 0, TimeSpan.Zero);

    private const string Payload = "{\"supplierTitle\":\"مورد\",\"rows\":[]}";

    private EfPublications Store() => new(Context);

    private static Publication NewPublication(string account = "account-1") =>
        Publication.Publish("token-" + account, account, "draft-1", version: 2, Published);

    [Fact]
    public async Task ThePayloadComesBackAsItWasPublishedRatherThanRebuilt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var publication = NewPublication();

        await Store().SaveAsync(publication, Payload, cancellationToken);
        var found = await Store().FindAsync(publication.Token, cancellationToken);

        Assert.NotNull(found);
        Assert.Equal(Payload, found!.Value.PayloadJson);
        Assert.Equal(publication.Version, found.Value.Publication.Version);
        Assert.Equal(publication.ExpiresAt, found.Value.Publication.ExpiresAt);
        Assert.Null(found.Value.Publication.UnpublishedAt);
    }

    [Fact]
    public async Task ATokenNobodyPublishedAnswersNothing()
    {
        Assert.Null(await Store().FindAsync("token-never-published", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WithdrawingKeepsTheFirstMomentAndLeavesTheLinkUnpublished()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var publication = NewPublication();

        await Store().SaveAsync(publication, Payload, cancellationToken);

        Assert.True(await Store().UnpublishAsync(publication.Token, "account-1", Published.AddHours(1), cancellationToken));
        Assert.True(await Store().UnpublishAsync(publication.Token, "account-1", Published.AddHours(5), cancellationToken));

        var found = await Store().FindAsync(publication.Token, cancellationToken);
        Assert.Equal(Published.AddHours(1), found!.Value.Publication.UnpublishedAt);
        Assert.Equal(PublicationState.Unpublished, found.Value.Publication.StateAt(Published.AddHours(6)));
    }

    [Fact]
    public async Task AnotherAccountCannotWithdrawSomebodyElsesLink()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var publication = NewPublication();

        await Store().SaveAsync(publication, Payload, cancellationToken);

        Assert.False(await Store().UnpublishAsync(publication.Token, "account-2", Published.AddHours(1), cancellationToken));

        var found = await Store().FindAsync(publication.Token, cancellationToken);
        Assert.Null(found!.Value.Publication.UnpublishedAt);
        Assert.Equal(PublicationState.Live, found.Value.Publication.StateAt(Published.AddHours(2)));
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerPublicationStoreTests : PublicationStoreTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresPublicationStoreTests : PublicationStoreTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
