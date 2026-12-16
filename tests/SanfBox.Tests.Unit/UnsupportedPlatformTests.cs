using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The plan names a Facebook page or group import path and allows a clear unsupported answer instead. The refusal is
/// worth a test of its own because it must fire on the platform's own hosts and nowhere near a shop whose name merely
/// contains the word: a substring match would turn a real store away.
/// </summary>
public sealed class UnsupportedPlatformTests
{
    [Theory]
    [InlineData("https://www.facebook.com/some-shop")]
    [InlineData("https://facebook.com/groups/123456")]
    [InlineData("https://m.facebook.com/some-shop")]
    [InlineData("https://fb.me/some-shop")]
    [InlineData("https://web.facebook.com/some-shop")]
    [InlineData("https://www.fb.com/some-shop")]
    public void AFacebookAddressIsDeclinedByName(string address)
    {
        Assert.True(StoreAddress.TryCreate(address, out var parsed, out var reason), reason);

        Assert.Equal("فيسبوك", UnsupportedPlatform.For(parsed));
    }

    [Theory]
    [InlineData("https://notfacebook.com/")]
    [InlineData("https://facebook.com.example.shop/")]
    [InlineData("https://myfacebook.example/")]
    [InlineData("https://getpalma.com/")]
    [InlineData("https://zid.sa/")]
    public void AShopWhoseNameMerelyContainsTheWordIsNotDeclined(string address)
    {
        Assert.True(StoreAddress.TryCreate(address, out var parsed, out var reason), reason);

        Assert.Null(UnsupportedPlatform.For(parsed));
    }

    [Theory]
    [InlineData("https://www.facebook.com/groups/123456", "فيسبوك")]
    [InlineData("facebook.com/some-shop", "فيسبوك")]
    public void AFacebookLinkPastedAsAChannelIsDeclinedTheSameWay(string input, string platform)
    {
        Assert.Equal(platform, UnsupportedPlatform.ForInput(input));
    }

    [Theory]
    [InlineData("@getpalma")]
    [InlineData("getpalma")]
    [InlineData("https://t.me/getpalma")]
    [InlineData("")]
    [InlineData(null)]
    public void AChannelNameIsNotTreatedAsAPlatform(string? input)
    {
        Assert.Null(UnsupportedPlatform.ForInput(input));
    }

    [Fact]
    public void TheSentenceSaysWhatToDoInsteadOfOnlyWhatIsRefused()
    {
        var sentence = UnsupportedPlatform.Sentence("فيسبوك");

        Assert.Contains("استيراد ملف", sentence, StringComparison.Ordinal);
        Assert.Contains("لينك المتجر", sentence, StringComparison.Ordinal);
    }
}
