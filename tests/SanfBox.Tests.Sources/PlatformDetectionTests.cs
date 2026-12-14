using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Sources;

public sealed class PlatformDetectionTests
{
    [Fact]
    public void EachPlatformsOwnAnswerIdentifiesIt()
    {
        Assert.Equal(StorePlatform.Shopify, PlatformSignature.Detect(new StoreProbes { ShopifyProducts = true }));
        Assert.Equal(StorePlatform.WooCommerce, PlatformSignature.Detect(new StoreProbes { WooStoreApi = true }));
        Assert.Equal(StorePlatform.Zid, PlatformSignature.Detect(new StoreProbes { ZidProducts = true }));
        Assert.Equal(StorePlatform.EasyOrders, PlatformSignature.Detect(new StoreProbes { EasyOrdersApi = true }));
    }

    [Fact]
    public void AShopThatAnsweredNothingIsReadTheSlowWay()
    {
        Assert.Equal(StorePlatform.Custom, PlatformSignature.Detect(new StoreProbes()));
        Assert.True(new StoreProbes().NothingAnswered);
    }

    [Fact]
    public void TheMoreSpecificPlatformWinsWhenAShopAnswersTwice()
    {
        // A Zid shop that also serves a /products.json file is still a Zid shop.
        Assert.Equal(StorePlatform.Zid, PlatformSignature.Detect(new StoreProbes { ShopifyProducts = true, ZidProducts = true }));
        Assert.Equal(StorePlatform.EasyOrders, PlatformSignature.Detect(new StoreProbes { EasyOrdersApi = true, ZidProducts = true }));
    }

    [Theory]
    [InlineData("getpalma.com", "getpalma.com", "https://getpalma.com")]
    [InlineData("https://getpalma.com/ar/products", "getpalma.com", "https://getpalma.com")]
    [InlineData("http://www.kadra.sa/p/1", "kadra.sa", "http://www.kadra.sa")]
    [InlineData("  https://shoetypes.co  ", "shoetypes.co", "https://shoetypes.co")]
    public void AShopLinkIsNormalisedToItsOwnAddress(string input, string host, string origin)
    {
        Assert.True(StoreAddress.TryCreate(input, out var address, out _));
        Assert.Equal(host, address.Host);
        Assert.Equal(origin, address.Origin);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a shop")]
    [InlineData("ftp://getpalma.com")]
    public void ALinkThatIsNotAShopIsRefused(string input)
    {
        Assert.False(StoreAddress.TryCreate(input, out _, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }
}
