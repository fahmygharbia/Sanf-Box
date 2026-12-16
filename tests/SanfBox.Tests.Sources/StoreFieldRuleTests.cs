using SanfBox.Domain.Sources;
using SanfBox.Infrastructure.Sources.EasyOrders;
using SanfBox.Infrastructure.Sources.Shopify;
using SanfBox.Infrastructure.Sources.WooCommerce;
using SanfBox.Infrastructure.Sources.Zid;

namespace SanfBox.Tests.Sources;

/// <summary>Stock is reported where the platform publishes it, and left empty everywhere else.</summary>
public sealed class StoreFieldRuleTests
{
    private static StoreAddress Address() => StoreAddress.TryCreate("https://shop.example", out var address, out _) ? address : throw new InvalidOperationException();

    private static FakeStoreHttp Shop(string path, string body) => new FakeStoreHttp()
        .Answers("https://shop.example" + path, body)
        .Answers("https://shop.example/", "<html><title>Shop</title></html>")
        .Answers("https://shop.example/robots.txt", "User-agent: *");

    [Fact]
    public async Task ZidAlwaysCarriesTheQuantity()
    {
        var http = Shop(
            "/api/v1/products?page=1&page_size=100",
            "{\"results\":[{\"id\":\"1\",\"name\":\"حذاء\",\"quantity\":41,\"price\":200,\"currency\":\"SAR\",\"html_url\":\"https://shop.example/p/1\"}],\"pages_count\":1}");

        var catalogue = await new ZidStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(41, catalogue.Products[0].Quantity);
    }

    [Fact]
    public async Task ShopifyCarriesNoQuantityBecauseItPublishesNone()
    {
        var http = Shop(
            "/products.json?limit=250&page=1",
            "{\"products\":[{\"id\":1,\"title\":\"Vest\",\"handle\":\"vest\",\"variants\":[{\"sku\":\"A1\",\"price\":\"99.00\",\"available\":true}]}]}");

        var catalogue = await new ShopifyStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Null(catalogue.Products[0].Quantity);
        Assert.Equal("متوفر", catalogue.Products[0].Availability);
    }

    [Fact]
    public async Task ShopifyTakesItsCurrencyFromTheShopAndPrintsNoneWhenTheShopSaysNothing()
    {
        var withCurrency = Shop("/products.json?limit=250&page=1", "{\"products\":[{\"id\":1,\"title\":\"Vest\",\"handle\":\"vest\",\"variants\":[{\"price\":\"99.00\"}]}]}")
            .Answers("https://shop.example/meta.json", "{\"name\":\"Palma\",\"currency\":\"EGP\"}");
        var catalogue = await new ShopifyStoreSource(withCurrency).ReadAsync(Address(), TestContext.Current.CancellationToken);
        Assert.Equal("EGP", catalogue.Products[0].Price!.Value.Currency);
        Assert.Equal("Palma", catalogue.Title);

        var withoutCurrency = Shop("/products.json?limit=250&page=1", "{\"products\":[{\"id\":1,\"title\":\"Vest\",\"handle\":\"vest\",\"variants\":[{\"price\":\"99.00\"}]}]}");
        var bare = await new ShopifyStoreSource(withoutCurrency).ReadAsync(Address(), TestContext.Current.CancellationToken);
        // Changed when money learned to hold "no currency": a shop that says nothing now yields null rather than an
        // empty string that reads like a currency code. The rule the test is about is unchanged - nothing is printed.
        Assert.Null(bare.Products[0].Price!.Value.Currency);
    }

    [Fact]
    public async Task EasyOrdersCarriesAQuantityOnlyWhenTheMerchantTracksStock()
    {
        var body = "{\"data\":[" +
            "{\"id\":\"1\",\"name\":\"tracked\",\"slug\":\"t\",\"price\":100,\"quantity\":116,\"track_stock\":true}," +
            "{\"id\":\"2\",\"name\":\"untracked\",\"slug\":\"u\",\"price\":100,\"quantity\":9999,\"track_stock\":false}," +
            "{\"id\":\"3\",\"name\":\"hidden\",\"slug\":\"h\",\"price\":100,\"quantity\":50,\"track_stock\":true,\"is_quantity_hidden\":true}" +
            "],\"totalPages\":1}";

        var http = Shop("/api/v1/products?limit=200&page=1", body);
        // EasyOrders reads from its own API host, so point that host at the same fake.
        http.Answers("https://api.easy-orders.net/api/v1/products?limit=200&page=1", body);
        http.Answers("https://api.easy-orders.net/api/v1/products?limit=200&page=1&page=1", body);

        var catalogue = await new EasyOrdersStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(116, catalogue.Products[0].Quantity);
        Assert.Null(catalogue.Products[1].Quantity);
        Assert.Null(catalogue.Products[2].Quantity);
    }

    [Fact]
    public async Task WooCarriesAQuantityOnlyWhenItStatesOne()
    {
        var body = "[" +
            "{\"id\":1,\"name\":\"a\",\"permalink\":\"https://shop.example/p/a\",\"sku\":\"A\",\"low_stock_remaining\":2,\"stock_availability\":\"Only 2 left in stock\",\"prices\":{\"price\":\"385045\",\"currency_code\":\"USD\",\"currency_minor_unit\":2}}," +
            "{\"id\":2,\"name\":\"b\",\"permalink\":\"https://shop.example/p/b\",\"low_stock_remaining\":null,\"prices\":{\"price\":\"1000\",\"currency_code\":\"USD\",\"currency_minor_unit\":2}}" +
            "]";

        var http = Shop("/wp-json/wc/store/v1/products?per_page=100&page=1", body)
            .Answers("https://shop.example/wp-json/wc/store/v1/products?per_page=100&page=2", "[]");

        var catalogue = await new WooCommerceStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(2, catalogue.Products[0].Quantity);
        Assert.Null(catalogue.Products[1].Quantity);
        Assert.Equal(3850.45m, catalogue.Products[0].Price!.Value.Amount);
        Assert.Equal("USD", catalogue.Products[0].Price!.Value.Currency);
    }
}
