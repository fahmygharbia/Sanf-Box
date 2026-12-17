using Microsoft.EntityFrameworkCore;
using SanfBox.Domain.Publishing;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The order store over the real model in memory, so its rules can be checked without a database server. The two engines are covered
/// by the live tests beside this one; these are the rules, and they do not depend on which engine runs them.
///
/// This exists because of a red: <c>TwoOrdersCannotCarryOneReference</c> failed on both engines with an empty collection, and an empty
/// collection is a symptom rather than a verdict. The store had been quietly rewriting another account's order instead of refusing the
/// collision, so the second order never existed. That is a rule about the store, and it is provable here in a second.
/// </summary>
public sealed class PilotOrderStoreInMemoryTests
{
    private static readonly DateTimeOffset Placed = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);

    private sealed class SeedContext : SanfBoxDbContext
    {
        public SeedContext(DbContextOptions<SeedContext> options) : base(options)
        {
        }
    }

    private static EfPilotOrders NewStore()
    {
        var options = new DbContextOptionsBuilder<SeedContext>()
            .UseInMemoryDatabase("orders-" + Guid.NewGuid().ToString("N"))
            .Options;

        return new EfPilotOrders(() => new SeedContext(options));
    }

    private static PilotOrder Order(int sequence = 1, string account = "account-1") =>
        PilotOrder.Place(account, "draft-1", version: 2, 4200m, "EGP", Placed, sequence);

    [Fact]
    public async Task AReferenceBelongingToAnotherAccountIsRefusedRatherThanRewritten()
    {
        var store = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        var first = Order();

        await store.SaveAsync(first, cancellationToken);

        var collision = await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.SaveAsync(Order(account: "account-2"), cancellationToken));
        Assert.Contains("belongs to another account", collision.Message, StringComparison.Ordinal);

        // The first order is untouched, and the second account owns nothing.
        var found = await store.FindAsync(first.Reference, cancellationToken);
        Assert.Equal("account-1", found!.AccountId);
        Assert.Equal(4200m, found.Amount);
        Assert.Empty(await store.ListAsync("account-2", cancellationToken));
    }

    [Fact]
    public async Task ConfirmingAndSpendingTheGrantSurviveTheStore()
    {
        var store = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        var paid = Placed.AddHours(2);
        var order = Order();
        await store.SaveAsync(order, cancellationToken);

        var confirmed = order.Confirm(new Settlement("bank-7781", 4200m, "operator@sanfbox", paid), paid);
        await store.SaveAsync(confirmed, cancellationToken);

        var found = await store.FindAsync(order.Reference, cancellationToken);
        Assert.Equal(PilotOrderState.Confirmed, found!.State);
        Assert.Equal("bank-7781", found.Settled!.Reference);
        Assert.Equal("operator@sanfbox", found.Settled.VerifiedBy);
        Assert.Equal(paid.AddDays(30), found.DownloadExpiresAt);

        var issued = found.IssueGrant("grant-token-1", paid).AttachFile("package.xlsx", "xlsx", [1, 2, 3], paid);
        await store.SaveAsync(issued, cancellationToken);

        var byToken = await store.FindByGrantAsync("grant-token-1", cancellationToken);
        Assert.Equal(order.Reference, byToken!.Reference);
        Assert.True(byToken.HasFile);
        Assert.Equal(new byte[] { 1, 2, 3 }, byToken.DeliveredBytes);

        await store.SaveAsync(byToken.ConsumeGrant("grant-token-1", paid.AddDays(1)), cancellationToken);
        var spent = await store.FindAsync(order.Reference, cancellationToken);
        Assert.Equal(paid.AddDays(1), spent!.GrantUsedAt);
        Assert.False(spent.GrantIsOpenAt(paid.AddDays(2)));
    }

    [Fact]
    public async Task ThePackAnOrderWasSoldFromIsRemembered()
    {
        var store = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        var order = PilotOrder.Place("account-1", "draft-1", 2, 4200m, "EGP", Placed, 1, packId: "pack-abc123");

        await store.SaveAsync(order, cancellationToken);
        var found = await store.FindAsync(order.Reference, cancellationToken);

        // The file a buyer receives is that pack's, so which pack the order was sold from has to survive the round trip.
        Assert.Equal("pack-abc123", found!.PackId);
    }

    [Fact]
    public async Task AGivenBackOrderKeepsTheSaleAndTheReason()
    {
        var store = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        var paid = Placed.AddHours(2);
        var order = Order().Confirm(new Settlement("bank-7781", 4200m, "operator", paid), paid);
        await store.SaveAsync(order, cancellationToken);

        await store.SaveAsync(
            order.GiveBack(4200m, "buyer changed their mind", "operator@sanfbox", paid.AddDays(1)),
            cancellationToken);

        var found = await store.FindAsync(order.Reference, cancellationToken);
        Assert.Equal(PilotOrderState.Refunded, found!.State);
        Assert.Equal(4200m, found.GivenBack!.Amount);
        Assert.Equal("buyer changed their mind", found.GivenBack.Reason);
        Assert.Equal("bank-7781", found.Settled!.Reference);
    }
}
