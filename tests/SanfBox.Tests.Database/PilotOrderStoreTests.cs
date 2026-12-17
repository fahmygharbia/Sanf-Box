using SanfBox.Domain.Publishing;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// Pilot orders against a real engine on both. What only a database can show: the reference is the key so a second order cannot
/// take it, the payment somebody verified comes back with its reference and who checked it, a refund comes back as a record rather
/// than as a deletion, and the day's count is what builds the next reference.
/// </summary>
public abstract class PilotOrderStoreTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Placed = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);

    private EfPilotOrders Store() => new(Context);

    private static PilotOrder NewOrder(int sequence = 1, string account = "account-1", decimal amount = 4200m) =>
        PilotOrder.Place(account, "draft-1", version: 2, amount, "EGP", Placed, sequence);

    [Fact]
    public async Task AnOrderComesBackAsItWasPlaced()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var order = NewOrder();

        await Store().SaveAsync(order, cancellationToken);
        var found = await Store().FindAsync(order.Reference, cancellationToken);

        Assert.NotNull(found);
        Assert.Equal(PilotOrderState.Pending, found!.State);
        Assert.Equal(4200m, found.Amount);
        Assert.Equal("EGP", found.Currency);
        Assert.Null(found.Settled);
        Assert.Null(found.DownloadExpiresAt);
    }

    [Fact]
    public async Task AReferenceNobodyPlacedAnswersNothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        Assert.Null(await Store().FindAsync("SFB-20261217-9999", cancellationToken));
    }

    [Fact]
    public async Task TwoOrdersCannotCarryOneReference()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var first = NewOrder();

        await Store().SaveAsync(first, cancellationToken);
        await Store().SaveAsync(NewOrder(sequence: 1, account: "account-2"), cancellationToken);

        // The second save found the existing row by key and moved it, so the reference still names one order and the account that
        // first placed it keeps it.
        var found = await Store().FindAsync(first.Reference, cancellationToken);
        Assert.Equal("account-1", found!.AccountId);
        Assert.Single(await Store().ListAsync("account-2", cancellationToken));
    }

    [Fact]
    public async Task ConfirmingKeepsTheEvidenceAndTheWindowAndASecondSaveDoesNotLoseIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var order = NewOrder();
        await Store().SaveAsync(order, cancellationToken);

        var paid = Placed.AddHours(2);
        var confirmed = order.Confirm(new Settlement("bank-7781", 4200m, "operator@sanfbox", paid), paid);
        await Store().SaveAsync(confirmed, cancellationToken);

        var found = await Store().FindAsync(order.Reference, cancellationToken);
        Assert.Equal(PilotOrderState.Confirmed, found!.State);
        Assert.Equal("bank-7781", found.Settled!.Reference);
        Assert.Equal(4200m, found.Settled.Amount);
        Assert.Equal("operator@sanfbox", found.Settled.VerifiedBy);
        Assert.Equal(paid, found.ConfirmedAt);
        Assert.Equal(paid.AddDays(30), found.DownloadExpiresAt);
        Assert.True(found.CanDownloadAt(paid.AddDays(1)));
        Assert.False(found.CanDownloadAt(paid.AddDays(31)));
    }

    [Fact]
    public async Task AGivenBackOrderComesBackAsARecordRatherThanAsADeletion()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var paid = Placed.AddHours(2);
        var order = NewOrder().Confirm(new Settlement("bank-7781", 4200m, "operator", paid), paid);
        await Store().SaveAsync(order, cancellationToken);

        var givenBack = order.GiveBack(4200m, "buyer changed their mind", "operator@sanfbox", paid.AddDays(1));
        await Store().SaveAsync(givenBack, cancellationToken);

        var found = await Store().FindAsync(order.Reference, cancellationToken);
        Assert.Equal(PilotOrderState.Refunded, found!.State);
        Assert.Equal(4200m, found.GivenBack!.Amount);
        Assert.Equal("buyer changed their mind", found.GivenBack.Reason);
        Assert.Equal("operator@sanfbox", found.GivenBack.RefundedBy);
        Assert.Equal("bank-7781", found.Settled!.Reference);
        Assert.False(found.CanDownloadAt(paid.AddDays(2)));
    }

    [Fact]
    public async Task ARejectedOrderKeepsItsReason()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var order = NewOrder().Reject("the reference never appeared on a statement", Placed.AddDays(1));

        await Store().SaveAsync(order, cancellationToken);
        var found = await Store().FindAsync(order.Reference, cancellationToken);

        Assert.Equal(PilotOrderState.Rejected, found!.State);
        Assert.Equal("the reference never appeared on a statement", found.RejectionReason);
        Assert.Equal(Placed.AddDays(1), found.RejectedAt);
    }

    [Fact]
    public async Task ADownloadTokenComesBackWithTheMomentItWasSpent()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var paid = Placed.AddHours(2);
        var order = NewOrder().Confirm(new Settlement("bank-7781", 4200m, "operator", paid), paid).IssueGrant("grant-token-1", paid);
        await Store().SaveAsync(order, cancellationToken);

        var issued = await Store().FindAsync(order.Reference, cancellationToken);
        Assert.Equal("grant-token-1", issued!.GrantToken);
        Assert.Null(issued.GrantUsedAt);
        Assert.True(issued.GrantIsOpenAt(paid.AddDays(1)));

        await Store().SaveAsync(issued.ConsumeGrant("grant-token-1", paid.AddDays(1)), cancellationToken);

        var spent = await Store().FindAsync(order.Reference, cancellationToken);
        Assert.Equal(paid.AddDays(1), spent!.GrantUsedAt);
        Assert.False(spent.GrantIsOpenAt(paid.AddDays(2)));
    }

    [Fact]
    public async Task ADownloadTokenFindsItsOrderAndATokenNobodyIssuedFindsNothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var paid = Placed.AddHours(2);
        var order = NewOrder().Confirm(new Settlement("bank-7781", 4200m, "operator", paid), paid).IssueGrant("grant-token-9", paid);
        await Store().SaveAsync(order, cancellationToken);

        var found = await Store().FindByGrantAsync("grant-token-9", cancellationToken);
        Assert.Equal(order.Reference, found!.Reference);
        Assert.Null(await Store().FindByGrantAsync("grant-token-nobody-issued", cancellationToken));
    }

    [Fact]
    public async Task OneAccountsOrdersAreItsOwnAndTheDayCountIsEverybodys()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Store().SaveAsync(NewOrder(sequence: 1, account: "account-1"), cancellationToken);
        await Store().SaveAsync(NewOrder(sequence: 2, account: "account-2"), cancellationToken);
        await Store().SaveAsync(
            PilotOrder.Place("account-1", "draft-2", 1, 100m, "EGP", Placed.AddDays(1), sequence: 1),
            cancellationToken);

        var mine = await Store().ListAsync("account-1", cancellationToken);
        Assert.Equal(2, mine.Count);
        Assert.All(mine, order => Assert.Equal("account-1", order.AccountId));

        // The count is across accounts on purpose: a reference is quoted to a person, so two accounts on one day must not both be
        // able to place "the first order".
        Assert.Equal(2, await Store().CountPlacedOnAsync(DateOnly.FromDateTime(Placed.UtcDateTime), cancellationToken));
        Assert.Equal(1, await Store().CountPlacedOnAsync(DateOnly.FromDateTime(Placed.UtcDateTime).AddDays(1), cancellationToken));
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerPilotOrderStoreTests : PilotOrderStoreTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresPilotOrderStoreTests : PilotOrderStoreTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
