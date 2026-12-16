using SanfBox.Domain.Sources;
using SanfBox.Infrastructure.Sources.EasyOrders;
using SanfBox.Infrastructure.Sources.WooCommerce;
using SanfBox.Infrastructure.Sources.Zid;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The plan asks for fixtures per supported adapter, not just for the one that was easiest to page. Each of these
/// walks a real shop's own list endpoint across more than one page, checks that the rows on the second page arrive
/// with their own price, SKU and stock, and checks that the read says it reached the end of the shop rather than
/// stopping quietly. Variants are a Shopify and custom-sitemap shape; these three publish one offer per row, and the
/// row is what is asserted here.
/// </summary>
public sealed class StoreAdapterPageWalks
{
    private static StoreAddress Address() =>
        StoreAddress.TryCreate("https://getpalma.com", out var address, out _) ? address : throw new InvalidOperationException();

    private static string ZidPage(int from, int count, int pagesCount) =>
        "{\"pages_count\":" + pagesCount + ",\"results\":[" + string.Join(',', Enumerable.Range(from, count).Select(id =>
            $"{{\"id\":{id},\"name\":\"منتج {id}\",\"sku\":\"ZID-{id}\",\"price\":\"120.00\",\"currency\":\"SAR\",\"quantity\":{id},\"in_stock\":true,\"slug\":\"p{id}\",\"updated_at\":\"2026-12-01T10:00:00Z\"}}")) + "]}";

    private static string WooPage(int from, int count) =>
        "[" + string.Join(',', Enumerable.Range(from, count).Select(id =>
            $"{{\"id\":{id},\"name\":\"Product {id}\",\"sku\":\"WOO-{id}\",\"permalink\":\"https://getpalma.com/p/{id}\",\"prices\":{{\"price\":\"12000\",\"currency_code\":\"EGP\",\"currency_minor_unit\":2}},\"stock_availability\":\"instock\",\"low_stock_remaining\":{id},\"images\":[{{\"src\":\"https://cdn.example/{id}.jpg\"}}],\"categories\":[{{\"name\":\"Vest\"}}]}}")) + "]";

    private static string EasyPage(int from, int count, int totalPages) =>
        "{\"totalPages\":" + totalPages + ",\"data\":[" + string.Join(',', Enumerable.Range(from, count).Select(id =>
            $"{{\"id\":\"e{id}\",\"name\":\"Product {id}\",\"sku\":\"EASY-{id}\",\"slug\":\"p{id}\",\"price\":150,\"track_stock\":true,\"quantity\":{id}}}")) + "]}";

    [Fact]
    public async Task ZidIsWalkedAcrossPagesAndSaysTheWholeShopWasRead()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/api/v1/products?page=1&page_size=100", ZidPage(1, 100, pagesCount: 2))
            .Answers("https://getpalma.com/api/v1/products?page=2&page_size=100", ZidPage(101, 100, pagesCount: 2));

        var catalogue = await new ZidStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(200, catalogue.Products.Count);
        Assert.Equal(2, catalogue.PagesRead);
        Assert.Equal(SourceCompleteness.Complete, catalogue.Notice.Completeness);
        Assert.True(catalogue.Notice.ClaimsFullHistory);

        // The second page's rows are rows, not filler: their own SKU, their own stock count, their own price.
        var second = catalogue.Products[100];
        Assert.Equal("ZID-101", second.Sku);
        Assert.Equal(101, second.Quantity);
        Assert.Equal("SAR", second.Price?.Currency);
        Assert.DoesNotContain("https://getpalma.com/api/v1/products?page=3&page_size=100", http.Requested);
    }

    [Fact]
    public async Task WooCommerceIsWalkedAcrossPagesAndStopsAtTheLastOneItIsToldAbout()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/wp-json/wc/store/v1/products?per_page=100&page=1", WooPage(1, 100))
            .Answers(
                "https://getpalma.com/wp-json/wc/store/v1/products?per_page=100&page=2",
                WooPage(101, 100),
                headers: new Dictionary<string, string> { ["X-WP-TotalPages"] = "2" });

        var catalogue = await new WooCommerceStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(200, catalogue.Products.Count);
        Assert.Equal(2, catalogue.PagesRead);
        Assert.Equal(SourceCompleteness.Complete, catalogue.Notice.Completeness);
        Assert.True(catalogue.Notice.ClaimsFullHistory);

        // WooCommerce publishes minor units and says how many there are: 12000 with a minor unit of 2 is 120.00.
        var second = catalogue.Products[100];
        Assert.Equal("WOO-101", second.Sku);
        Assert.Equal(120m, second.Price?.Amount);
        Assert.Equal("EGP", second.Price?.Currency);
        Assert.DoesNotContain("https://getpalma.com/wp-json/wc/store/v1/products?per_page=100&page=3", http.Requested);
    }

    [Fact]
    public async Task EasyOrdersIsWalkedAcrossPagesAndSaysTheWholeShopWasRead()
    {
        var http = new FakeStoreHttp()
            .Answers("https://api.easy-orders.net/api/v1/products?limit=200&page=1", EasyPage(1, 200, totalPages: 2))
            .Answers("https://api.easy-orders.net/api/v1/products?limit=200&page=2", EasyPage(201, 200, totalPages: 2));

        var catalogue = await new EasyOrdersStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(400, catalogue.Products.Count);
        Assert.Equal(2, catalogue.PagesRead);
        Assert.Equal(SourceCompleteness.Complete, catalogue.Notice.Completeness);
        Assert.True(catalogue.Notice.ClaimsFullHistory);

        var second = catalogue.Products[200];
        Assert.Equal("EASY-201", second.Sku);
        Assert.Equal(201, second.Quantity);
        Assert.DoesNotContain("https://api.easy-orders.net/api/v1/products?limit=200&page=3", http.Requested);
    }
}
