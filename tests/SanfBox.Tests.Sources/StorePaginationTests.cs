using SanfBox.Application.Ports;
using SanfBox.Domain.Sources;
using SanfBox.Infrastructure.Sources.Shopify;
using SanfBox.Infrastructure.Sources.Custom;
using SanfBox.Infrastructure.Sources.EasyOrders;
using SanfBox.Infrastructure.Sources.WooCommerce;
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
    public async Task AShopThatRunsOutIsCompleteAndMaySaySo()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/products.json?limit=250&page=1", ShopifyPage(1, 3))
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>");

        var catalogue = await new ShopifyStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.True(catalogue.Notice.ClaimsFullHistory);
        Assert.Equal(SourceCompleteness.Complete, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.RanOut, catalogue.Notice.StoppedBecause);
        Assert.Null(catalogue.Notice.Sentence);
    }

    [Fact]
    public async Task APageThatFailsAfterTheFirstLeavesAPartialReadThatSaysSo()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/products.json?limit=250&page=1", ShopifyPage(1, 250))
            .Answers("https://getpalma.com/products.json?limit=250&page=2", "{\"error\":\"busy\"}", status: 500)
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>");

        var catalogue = await new ShopifyStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        // The first page is kept; the read does not claim to be the whole shop.
        Assert.Equal(250, catalogue.Products.Count);
        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, catalogue.Notice.StoppedBecause);
        Assert.False(catalogue.Notice.ClaimsFullHistory);
        Assert.NotNull(catalogue.Notice.Sentence);
        Assert.Contains("250", catalogue.Notice.Sentence!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AShopWithMorePagesThanTheCeilingIsCappedRatherThanCalledComplete()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/products.json?limit=250&page=1", ShopifyPage(1, 250))
            .Answers("https://getpalma.com/products.json?limit=250&page=2", ShopifyPage(251, 250))
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>");

        var catalogue = await new ShopifyStoreSource(http, maxPages: 2).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(500, catalogue.Products.Count);
        Assert.Equal(SourceCompleteness.Capped, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageCap, catalogue.Notice.StoppedBecause);
        Assert.False(catalogue.Notice.ClaimsFullHistory);
        Assert.Contains("2", catalogue.Notice.Sentence!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AProductCeilingStopsTheReadAndTheNoticeSaysWhatWasRead()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/products.json?limit=250&page=1", ShopifyPage(1, 250))
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>");

        var catalogue = await new ShopifyStoreSource(http, maxProducts: 200).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(SourceCompleteness.Capped, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.ProductCap, catalogue.Notice.StoppedBecause);
        Assert.Equal(250, catalogue.Notice.ProductsRead);
    }

    [Fact]
    public async Task AnExplicitEmptyArrayIsTheOnlyThingThatMeansTheShopRanOut()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/products.json?limit=250&page=1", ShopifyPage(1, 2))
            .Answers("https://getpalma.com/products.json?limit=250&page=2", "{\"products\":[]}")
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>");

        var catalogue = await new ShopifyStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(2, catalogue.Products.Count);
        Assert.Equal(SourceCompleteness.Complete, catalogue.Notice.Completeness);
        Assert.True(catalogue.Notice.ClaimsFullHistory);
    }

    [Fact]
    public async Task APageWithNoProductsPropertyIsAFailedPageNotAnEmptyShop()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/products.json?limit=250&page=1", ShopifyPage(1, 250))
            .Answers("https://getpalma.com/products.json?limit=250&page=2", "{\"ok\":true}")
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>");

        var catalogue = await new ShopifyStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(250, catalogue.Products.Count);
        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, catalogue.Notice.StoppedBecause);
        Assert.False(catalogue.Notice.ClaimsFullHistory);
    }

    [Fact]
    public async Task AProductsValueThatIsNotAnArrayIsAFailedPageToo()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/products.json?limit=250&page=1", ShopifyPage(1, 250))
            .Answers("https://getpalma.com/products.json?limit=250&page=2", "{\"products\":{\"error\":\"nope\"}}")
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>");

        var catalogue = await new ShopifyStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, catalogue.Notice.StoppedBecause);
    }

    [Fact]
    public async Task AMalformedFirstPageIsRefusedRatherThanReadAsAnEmptyShop()
    {
        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/products.json?limit=250&page=1", "{\"ok\":true}")
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>");

        await Assert.ThrowsAsync<StoreSourceException>(() =>
            new ShopifyStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ZidReportsAPartialReadWhenALaterPageFails()
    {
        static string ZidPage(int from, int count) =>
            "{\"results\":[" + string.Join(',', Enumerable.Range(from, count).Select(id =>
                $"{{\"id\":{id},\"name\":\"Product {id}\",\"slug\":\"p{id}\",\"price\":\"120.00\"}}")) + "],\"pages_count\":5}";

        var http = new FakeStoreHttp()
            .Answers("https://getpalma.com/api/v1/products?page=1&page_size=100", ZidPage(1, 100))
            .Answers("https://getpalma.com/api/v1/products?page=2&page_size=100", "{\"error\":\"busy\"}", status: 500)
            .Answers("https://getpalma.com/", "<html><head><title>Palma</title></head></html>");

        var catalogue = await new ZidStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, catalogue.Notice.StoppedBecause);
        Assert.Equal(100, catalogue.Notice.ProductsRead);
    }

    [Fact]
    public async Task ZidRefusesAMalformedFirstPageAndKeepsWhatItHadFromAMalformedLaterOne()
    {
        static string ZidPage(int from, int count) =>
            "{\"results\":[" + string.Join(',', Enumerable.Range(from, count).Select(i =>
                $"{{\"id\":\"{i}\",\"name\":\"حذاء {i}\",\"sku\":\"Z{i}\",\"price\":200,\"currency\":\"SAR\",\"html_url\":\"https://shoetypes.co/products/z{i}\"}}"))
            + "],\"page_size\":100,\"pages_count\":3}";

        var first = new FakeStoreHttp()
            .Answers("https://getpalma.com/api/v1/products?page=1&page_size=100", "{\"count\":250}")
            .Answers("https://getpalma.com/", "<html><title>Shoe Types</title></html>");

        await Assert.ThrowsAsync<StoreSourceException>(() =>
            new ZidStoreSource(first).ReadAsync(Address(), TestContext.Current.CancellationToken));

        var later = new FakeStoreHttp()
            .Answers("https://getpalma.com/api/v1/products?page=1&page_size=100", ZidPage(1, 100))
            .Answers("https://getpalma.com/api/v1/products?page=2&page_size=100", "not json at all")
            .Answers("https://getpalma.com/", "<html><title>Shoe Types</title></html>");

        var catalogue = await new ZidStoreSource(later).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(100, catalogue.Products.Count);
        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, catalogue.Notice.StoppedBecause);
    }

    [Fact]
    public async Task WooCommerceRefusesAMalformedFirstPageAndKeepsWhatItHadFromALaterOne()
    {
        static string WooPage(int from, int count) =>
            "[" + string.Join(',', Enumerable.Range(from, count).Select(i =>
                $"{{\"id\":{i},\"name\":\"Product {i}\",\"permalink\":\"https://getpalma.com/p/{i}\",\"prices\":{{\"price\":\"12000\",\"currency_code\":\"EGP\"}}}}")) + "]";

        var first = new FakeStoreHttp()
            .Answers("https://getpalma.com/wp-json/wc/store/v1/products?per_page=100&page=1", "{\"error\":\"no\"}")
            .Answers("https://getpalma.com/", "<html><title>Palma</title></html>");

        await Assert.ThrowsAsync<StoreSourceException>(() =>
            new WooCommerceStoreSource(first).ReadAsync(Address(), TestContext.Current.CancellationToken));

        var later = new FakeStoreHttp()
            .Answers("https://getpalma.com/wp-json/wc/store/v1/products?per_page=100&page=1", WooPage(1, 100))
            .Answers("https://getpalma.com/wp-json/wc/store/v1/products?per_page=100&page=2", "<html>not json</html>")
            .Answers("https://getpalma.com/", "<html><title>Palma</title></html>");

        var catalogue = await new WooCommerceStoreSource(later).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(100, catalogue.Products.Count);
        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, catalogue.Notice.StoppedBecause);
    }

    [Fact]
    public async Task EasyOrdersRefusesAMalformedFirstPageAndKeepsWhatItHadFromALaterOne()
    {
        static string EasyPage(int from, int count) =>
            "{\"data\":[" + string.Join(',', Enumerable.Range(from, count).Select(i =>
                $"{{\"id\":\"{i}\",\"name\":\"Product {i}\",\"price\":100,\"sku\":\"E{i}\"}}")) + "],\"totalPages\":3}";

        var later = new FakeStoreHttp()
            .Answers("https://api.easy-orders.net/api/v1/products?limit=200&page=1", EasyPage(1, 200))
            .Answers("https://api.easy-orders.net/api/v1/products?limit=200&page=2", "{\"unexpected\":true}")
            .Answers("https://getpalma.com/", "<html><title>Palma</title></html>");

        var catalogue = await new EasyOrdersStoreSource(later).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(200, catalogue.Products.Count);
        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, catalogue.Notice.StoppedBecause);

        var first = new FakeStoreHttp()
            .Answers("https://api.easy-orders.net/api/v1/products?limit=200&page=1", "{\"unexpected\":true}")
            .Answers("https://getpalma.com/", "<html><title>Palma</title></html>");

        await Assert.ThrowsAsync<StoreSourceException>(() =>
            new EasyOrdersStoreSource(first).ReadAsync(Address(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ACustomProductPageThatStatesNoProductIsAFailedPageAndAPageWithOnlySuchPagesIsRefused()
    {
        static string ProductPage(string name, string sku) =>
            "<html><script type=\"application/ld+json\">{\"@type\":\"Product\",\"name\":\"" + name + "\",\"sku\":\"" + sku + "\",\"offers\":{\"price\":\"10\",\"priceCurrency\":\"EGP\"}}</script></html>";

        var sitemap = "<urlset><url><loc>https://getpalma.com/product/one</loc></url><url><loc>https://getpalma.com/product/two</loc></url></urlset>";

        var partial = new FakeStoreHttp()
            .Answers("https://getpalma.com/sitemap.xml", sitemap)
            .Answers("https://getpalma.com/product/one", ProductPage("One", "C1"))
            .Answers("https://getpalma.com/product/two", "<html><script type=\"application/ld+json\">{\"@type\":\"WebPage\",\"name\":\"Nothing\"}</script></html>")
            .Answers("https://getpalma.com/", "<html><title>Palma</title></html>");

        var catalogue = await new CustomStoreSource(partial).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Single(catalogue.Products);
        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, catalogue.Notice.StoppedBecause);
        Assert.False(catalogue.Notice.ClaimsFullHistory);

        var nothing = new FakeStoreHttp()
            .Answers("https://getpalma.com/sitemap.xml", "<urlset><url><loc>https://getpalma.com/product/one</loc></url></urlset>")
            .Answers("https://getpalma.com/product/one", "<html><script type=\"application/ld+json\">{\"@type\":\"WebPage\"}</script></html>")
            .Answers("https://getpalma.com/", "<html><title>Palma</title></html>");

        await Assert.ThrowsAsync<StoreSourceException>(() =>
            new CustomStoreSource(nothing).ReadAsync(Address(), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ACustomShopWithNoProductPagesIsRefusedAndAnUnparseableProductPageIsPartial()
    {
        var empty = new FakeStoreHttp()
            .Answers("https://getpalma.com/sitemap.xml", "<urlset><url><loc>https://getpalma.com/about</loc></url></urlset>")
            .Answers("https://getpalma.com/sitemap_index.xml", "<sitemapindex></sitemapindex>")
            .Answers("https://getpalma.com/sitemap-products.xml", "<urlset></urlset>")
            .Answers("https://getpalma.com/", "<html><title>Palma</title></html>");

        await Assert.ThrowsAsync<StoreSourceException>(() =>
            new CustomStoreSource(empty).ReadAsync(Address(), TestContext.Current.CancellationToken));

        var broken = new FakeStoreHttp()
            .Answers("https://getpalma.com/sitemap.xml", "<urlset><url><loc>https://getpalma.com/product/one</loc></url><url><loc>https://getpalma.com/product/two</loc></url></urlset>")
            .Answers("https://getpalma.com/product/one", "<html><script type=\"application/ld+json\">{\"@type\":\"Product\",\"name\":\"One\",\"sku\":\"C1\",\"offers\":{\"price\":\"10\",\"priceCurrency\":\"EGP\"}}</script></html>")
            .Answers("https://getpalma.com/product/two", "<html><script type=\"application/ld+json\">{not json</script></html>")
            .Answers("https://getpalma.com/", "<html><title>Palma</title></html>");

        var catalogue = await new CustomStoreSource(broken).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Single(catalogue.Products);
        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, catalogue.Notice.StoppedBecause);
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
