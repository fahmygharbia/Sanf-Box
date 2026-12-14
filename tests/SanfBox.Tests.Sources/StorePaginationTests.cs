using SanfBox.Domain.Sources;
using SanfBox.Infrastructure.Sources.Shopify;
using SanfBox.Infrastructure.Sources.Zid;

namespace SanfBox.Tests.Sources;

/// <summary>The caller asks once and gets the whole shop: the adapter is the only thing that pages.</summary>
public sealed class StorePaginationTests
{
    private static StoreAddress Address() => StoreAddress.TryCreate("https://getpalma.com", out var address, out _) ? address : throw new InvalidOperationException();

    private static string ShopifyPage(int from, int count) =>
        "{\"products\":[" + string.Join(',', Enumerable.Range(from, count).Select(id =>
            $"{{\"id\":{id},\"title\":\"Product {id}\",\"handle\":\"p{id}\",\"product_type\":\"Vest\",\"updated_at\":\"2026-12-01T10:00:00Z\",\"images\":[{{\"src\":\"https://cdn.example/{id}.jpg\"}}],\"variants\":[{{\"id\":{id},\"sku\":\"SKU{id}\",\"price\":\"120.00\",\"available\":true}}]}}")) + "]}";

    [Fact]
    public async Task ShopifyIsWalkedUntilTheShopRunsOut()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/products.json?limit=250&page=1", ShopifyPage(1, 250))
            .Answers("https://getpalma.com/products.json?limit=250&page=2", ShopifyPage(251, 250))
            .Answers("https://getpalma.com/products.json?limit=250&page=3", ShopifyPage(501, 77))
            .Answers("https://getpalma.com/products.json?limit=250&page=4", "{\"products\":[]}")
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>")
            .Answers("https://getpalma.com/robots.txt", "User-agent: *\nAllow: /");

        var catalogue = await new ShopifyStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(577, catalogue.Products.Count);
        Assert.Equal(3, catalogue.PagesRead);
        Assert.Equal("Palma", catalogue.Title);
        // A short page is the end of the shop: page 4 is never requested.
        Assert.DoesNotContain("https://getpalma.com/products.json?limit=250&page=4", http.Requested);
    }

    [Fact]
    public async Task ZidIsWalkedUntilItsLastPage()
    {
        static string ZidPage(int page, int count) =>
            "{\"results\":[" + string.Join(',', Enumerable.Range(1, count).Select(i =>
                $"{{\"id\":\"{page}-{i}\",\"name\":\"حذاء {i}\",\"sku\":\"Z{i}\",\"quantity\":{i},\"price\":200,\"effective_price\":150,\"currency\":\"SAR\",\"in_stock\":true,\"main_image\":\"https://cdn.example/z{i}.jpg\",\"html_url\":\"https://shoetypes.co/products/z{i}\"}}"))
            + "],\"count\":250,\"page\":" + page + ",\"page_size\":100,\"pages_count\":3}";

        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/api/v1/products?page=1&page_size=100", ZidPage(1, 100))
            .Answers("https://getpalma.com/api/v1/products?page=2&page_size=100", ZidPage(2, 100))
            .Answers("https://getpalma.com/api/v1/products?page=3&page_size=100", ZidPage(3, 50))
            .Answers("https://getpalma.com/", "<html><title>Shoe Types</title></html>")
            .Answers("https://getpalma.com/robots.txt", "User-agent: *");

        var catalogue = await new ZidStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(250, catalogue.Products.Count);
        Assert.Equal(3, catalogue.PagesRead);
    }
}
