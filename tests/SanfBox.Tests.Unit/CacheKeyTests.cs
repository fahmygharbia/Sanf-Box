using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A cache key may only match when everything that produced the reading matches. The failure it prevents is one account
/// being served another account's reading, which is a permission problem, not a performance one.
/// </summary>
public sealed class CacheKeyTests
{
    private static string Key(string account = "account-1", string scope = "pack", string version = "v1", string window = "30d", string config = "local") =>
        CacheKey.For("jokergomla", account, scope, version, window, config);

    [Fact]
    public void TheSamePartsGiveTheSameKey()
    {
        Assert.Equal(Key(), Key());
    }

    [Fact]
    public void ADifferentAccountNeverSharesAKey()
    {
        Assert.NotEqual(Key(), Key(account: "account-2"));
    }

    [Fact]
    public void ADifferentWindowOrConfigChangesTheKey()
    {
        Assert.NotEqual(Key(), Key(window: "7d"));
        Assert.NotEqual(Key(), Key(config: "vision"));
        Assert.NotEqual(Key(), Key(version: "v2"));
        Assert.NotEqual(Key(), Key(scope: "preview"));
    }

    [Fact]
    public void AMissingPartIsRefusedRatherThanKeyedAsEmpty()
    {
        // An empty account would mean "everybody", which is how two accounts end up sharing a reading.
        Assert.Throws<ArgumentException>(() => Key(account: "  "));
        Assert.Throws<ArgumentException>(() => Key(scope: ""));
        Assert.Throws<ArgumentException>(() => CacheKey.For(" ", "account-1", "pack", "v1", "30d", "local"));
    }

    [Fact]
    public void ValuesCannotBeArrangedToLookLikeOtherParts()
    {
        // The parts are length-prefixed, so a separator inside a value cannot make two different inputs hash the same way.
        var first = CacheKey.For("a:b", "c", "pack", "v1", "30d", "local");
        var second = CacheKey.For("a", "b:c", "pack", "v1", "30d", "local");

        Assert.NotEqual(first, second);
    }
}
