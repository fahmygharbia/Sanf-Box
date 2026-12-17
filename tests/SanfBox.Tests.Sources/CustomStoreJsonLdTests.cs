using SanfBox.Domain.Sources;
using SanfBox.Infrastructure.Sources.Custom;

namespace SanfBox.Tests.Sources;

/// <summary>
/// A shop on none of the platforms, read from its sitemap and its JSON-LD. The shapes here are the ones real shops emit: an
/// `offers` array rather than an object, an array that leads with a variant stating no price, a price with no currency, and a
/// sitemap index whose children hold the product pages. The product data is invented; only the shapes are taken from what a
/// real shop served, because the repository is public and no supplier content belongs in it.
/// </summary>
public sealed class CustomStoreJsonLdTests
{
    private static StoreAddress Address() =>
        StoreAddress.TryCreate("https://shop.example", out var address, out _) ? address : throw new InvalidOperationException();

    private static string Page(string jsonLd) =>
        "<html><head><title>Shop</title><script type=\"application/ld+json\">" + jsonLd + "</script></head><body></body></html>";

    private static FakeStoreHttp Shop(string sitemap, params (string Path, string Body)[] pages)
    {
        var http = new FakeStoreHttp()
            .Answers("https://shop.example/sitemap.xml", sitemap)
            .Answers("https://shop.example/", "<html><title>Shop</title></html>")
            .Answers("https://shop.example/robots.txt", "User-agent: *");

        foreach (var (path, body) in pages)
        {
            http.Answers("https://shop.example" + path, body);
        }

        return http;
    }

    /// <summary>The array form is the one a real Shopify shop serves, and reading only the object form lost every price.</summary>
    [Fact]
    public async Task AnOffersArrayYieldsThePriceAndItsCurrency()
    {
        var http = Shop(
            "<urlset><url><loc>https://shop.example/products/shorts</loc></url></urlset>",
            ("/products/shorts", Page(
                "{\"@context\":\"https://schema.org\",\"@type\":\"Product\",\"name\":\"شورت\",\"sku\":\"A1\"," +
                "\"offers\":[{\"@type\":\"Offer\",\"price\":40,\"priceCurrency\":\"USD\",\"availability\":\"https://schema.org/InStock\"}]}")));

        var catalogue = await new CustomStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        var product = Assert.Single(catalogue.Products);
        Assert.NotNull(product.Price);
        Assert.Equal(40m, product.Price!.Value.Amount);
        Assert.Equal("USD", product.Price!.Value.Currency);
        Assert.Equal("متوفر", product.Availability);
    }

    /// <summary>An array can lead with a variant that states no price; the first offer that states one is the answer.</summary>
    [Fact]
    public async Task AnArrayThatLeadsWithAnUnpricedOfferStillFindsThePricedOne()
    {
        var http = Shop(
            "<urlset><url><loc>https://shop.example/products/shorts</loc></url></urlset>",
            ("/products/shorts", Page(
                "{\"@context\":\"https://schema.org\",\"@type\":\"Product\",\"name\":\"شورت\"," +
                "\"offers\":[{\"@type\":\"Offer\",\"availability\":\"https://schema.org/OutOfStock\"}," +
                "{\"@type\":\"Offer\",\"price\":\"55.50\",\"priceCurrency\":\"USD\"}]}")));

        var catalogue = await new CustomStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        var product = Assert.Single(catalogue.Products);
        Assert.Equal(55.50m, product.Price!.Value.Amount);
        Assert.Equal("USD", product.Price!.Value.Currency);
    }

    /// <summary>
    /// A price with no currency keeps its amount and carries no currency - `Money` allows a null one for exactly this case -
    /// rather than being labelled EGP, which would put Egyptian pounds on a foreign shop's figure.
    /// </summary>
    [Fact]
    public async Task APriceWithNoCurrencyIsKeptWithoutOneRatherThanLabelledEgp()
    {
        var http = Shop(
            "<urlset><url><loc>https://shop.example/products/shorts</loc></url></urlset>",
            ("/products/shorts", Page(
                "{\"@context\":\"https://schema.org\",\"@type\":\"Product\",\"name\":\"شورت\"," +
                "\"offers\":[{\"@type\":\"Offer\",\"price\":40}]}")));

        var catalogue = await new CustomStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        var price = Assert.Single(catalogue.Products).Price;
        Assert.NotNull(price);
        Assert.Equal(40m, price!.Value.Amount);
        Assert.Null(price.Value.Currency);
    }

    /// <summary>
    /// A shop's own placeholder is not a picture of the product: a real shop serves .../no-image-2048-....gif for products it
    /// has no photograph of, and attaching that graphic to the pack would present it as the thing being sold.
    /// </summary>
    [Fact]
    public async Task AShopsPlaceholderImageIsTreatedAsNoPicture()
    {
        var http = Shop(
            "<urlset><url><loc>https://shop.example/products/shorts</loc></url></urlset>",
            ("/products/shorts", Page(
                "{\"@context\":\"https://schema.org\",\"@type\":\"Product\",\"name\":\"شورت\"," +
                "\"image\":\"https://shop.example/cdn/storefront/assets/no-image-2048-a2addb12_348x.gif\"}")));

        var catalogue = await new CustomStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Null(Assert.Single(catalogue.Products).ImageUrl);
    }

    [Fact]
    public async Task ARealPictureIsKept()
    {
        var http = Shop(
            "<urlset><url><loc>https://shop.example/products/shorts</loc></url></urlset>",
            ("/products/shorts", Page(
                "{\"@context\":\"https://schema.org\",\"@type\":\"Product\",\"name\":\"شورت\"," +
                "\"image\":[\"https://cdn.shop.example/files/shorts.webp?v=1\"]}")));

        var catalogue = await new CustomStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal("https://cdn.shop.example/files/shorts.webp?v=1", Assert.Single(catalogue.Products).ImageUrl);
    }

    /// <summary>
    /// More children than the cap allows: eight are read, the flag says the cap ended it, and the notice is partial rather
    /// than complete. Without this the cap and the flag could be deleted and every other test would still pass.
    /// </summary>
    [Fact]
    public async Task AnIndexWithMoreChildrenThanTheCapIsReadPartlyAndSaysSo()
    {
        var index = new System.Text.StringBuilder("<sitemapindex>");
        var http = new FakeStoreHttp()
            .Answers("https://shop.example/", "<html><title>Shop</title></html>")
            .Answers("https://shop.example/robots.txt", "User-agent: *");

        for (var number = 1; number <= 10; number++)
        {
            index.Append($"<sitemap><loc>https://shop.example/sitemap_products_{number}.xml</loc></sitemap>");
            http.Answers(
                $"https://shop.example/sitemap_products_{number}.xml",
                $"<urlset><url><loc>https://shop.example/products/shorts-{number}</loc></url></urlset>");
            http.Answers(
                $"https://shop.example/products/shorts-{number}",
                Page($"{{\"@context\":\"https://schema.org\",\"@type\":\"Product\",\"name\":\"شورت {number}\"}}"));
        }

        http.Answers("https://shop.example/sitemap.xml", index.Append("</sitemapindex>").ToString());

        var catalogue = await new CustomStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Equal(8, catalogue.Products.Count);
        Assert.Equal(9, catalogue.Notice.SitemapsRead);
        Assert.True(catalogue.Notice.SitemapCapReached);
        Assert.Equal(SourceCompleteness.Partial, catalogue.Notice.Completeness);
    }

    /// <summary>
    /// The index a real shop serves points at children with a query string on them - `sitemap_products_1.xml?from=...` - and
    /// requiring a plain `.xml` ending missed every one of them, so the shop read as empty. This is that shape.
    /// </summary>
    [Fact]
    public async Task ASitemapIndexWhoseChildrenCarryAQueryStringIsStillFollowed()
    {
        var http = Shop(
            "<sitemapindex><sitemap><loc>https://shop.example/sitemap_products_1.xml?from=1&amp;to=99</loc></sitemap></sitemapindex>",
            ("/sitemap_products_1.xml?from=1&to=99", "<urlset><url><loc>https://shop.example/products/shorts</loc></url></urlset>"),
            ("/products/shorts", Page("{\"@context\":\"https://schema.org\",\"@type\":\"Product\",\"name\":\"شورت\"}")));

        var catalogue = await new CustomStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Single(catalogue.Products);
        Assert.Equal(2, catalogue.Notice.SitemapsRead);
    }

    /// <summary>A sitemap index is the normal shape for a shop; its children hold the product pages.</summary>
    [Fact]
    public async Task ASitemapIndexIsFollowedOneLevel()
    {
        var http = Shop(
            "<sitemapindex><sitemap><loc>https://shop.example/sitemap_products_1.xml</loc></sitemap>" +
            "<sitemap><loc>https://shop.example/sitemap_pages_1.xml</loc></sitemap></sitemapindex>",
            ("/sitemap_products_1.xml", "<urlset><url><loc>https://shop.example/products/shorts</loc></url></urlset>"),
            ("/sitemap_pages_1.xml", "<urlset><url><loc>https://shop.example/pages/about</loc></url></urlset>"),
            ("/products/shorts", Page("{\"@context\":\"https://schema.org\",\"@type\":\"Product\",\"name\":\"شورت\"}")));

        var catalogue = await new CustomStoreSource(http).ReadAsync(Address(), TestContext.Current.CancellationToken);

        Assert.Single(catalogue.Products);
        // The read says how many sitemaps it opened and whether the cap stopped it, so a capped index is visible rather than
        // silently short: the index plus its two children.
        Assert.Equal(3, catalogue.Notice.SitemapsRead);
        Assert.False(catalogue.Notice.SitemapCapReached);
    }
}
