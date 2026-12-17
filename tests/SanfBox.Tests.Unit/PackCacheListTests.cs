using SanfBox.Application.Suppliers;


namespace SanfBox.Tests.Unit;

/// <summary>
/// Reading the pack cache's list. A build belongs to the account that built it, and a list is a read, so one account's list cannot
/// contain another's build - the same boundary as the order store's write, which a test caught before a customer did.
/// </summary>
public sealed class PackCacheListTests
{
    private static readonly DateTimeOffset Built = new(2026, 12, 17, 20, 0, 0, TimeSpan.Zero);

    private static PackCacheSummary Summary(string id, string? account) => new(
        id,
        SupplierKind.TelegramChannel,
        "@supplier" + id,
        Built,
        ProductCount: 12,
        ImageCount: 4,
        Reader: "vision",
        DocxBytes: 100,
        PdfBytes: 200,
        SummaryJson: "{}",
        AccountId: account);

    [Fact]
    public void OneAccountsListCannotContainAnotherAccountsBuild()
    {
        var all = new[] { Summary("a", "account-1"), Summary("b", "account-2"), Summary("c", "account-1") };

        var mine = PackCacheList.ForAccount(all, "account-1");

        Assert.Equal(2, mine.Count);
        Assert.All(mine, pack => Assert.Equal("account-1", pack.AccountId));
        Assert.DoesNotContain(mine, pack => pack.Id == "b");
    }

    [Fact]
    public void ABuildWithNoOwnerIsNobodysAndIsNeverReturned()
    {
        var all = new[] { Summary("a", "account-1"), Summary("orphan", null), Summary("empty", "") };

        var mine = PackCacheList.ForAccount(all, "account-1");

        // A row written before the account was carried cannot be attributed, and guessing an owner is how a leak gets shipped.
        Assert.Single(mine);
        Assert.Equal("a", mine[0].Id);
        Assert.Empty(PackCacheList.ForAccount(all, "account-2"));
    }
}
