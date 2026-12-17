using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Sources;

namespace SanfBox.Infrastructure.Sources.Custom;

/// <summary>
/// A shop on none of the platforms: its sitemap says which pages are products, and each product page
/// states itself in JSON-LD. Slower by nature, so the read is bounded and says how far it got.
/// </summary>
public sealed partial class CustomStoreSource : IStoreSource
{
    private const int MaxProducts = 300;

    /// <summary>
    /// How many child sitemaps one index may point us at. A shop with thousands of products splits them across many files;
    /// following all of them is a crawl nobody asked for, so the read follows a few and says when the cap stopped it.
    /// </summary>
    private const int MaxChildSitemaps = 8;

    private readonly IStoreHttp _http;

    public CustomStoreSource(IStoreHttp http) => _http = http;

    public StorePlatform Platform => StorePlatform.Custom;

    public async Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);

        var (urls, sitemapsRead, sitemapCapReached) = await ProductUrlsAsync(address, cancellationToken).ConfigureAwait(false);
        if (urls.Count == 0)
        {
            // No product page anywhere in the shop's sitemaps is a shop we could not read, not an empty catalogue.
            throw new StoreSourceException(Platform, $"مفيش صفحات منتجات في خرائط موقع {address.Host}، فمش قادرين نقرا المتجر.");
        }

        var products = new List<StoreProduct>();

        var pageFailed = false;
        var capped = urls.Count > MaxProducts;

        foreach (var url in urls.Take(MaxProducts))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var response = await _http.GetAsync(url, null, cancellationToken).ConfigureAwait(false);
            if (response is not { IsSuccess: true })
            {
                // A product page that did not answer is a page that did not answer: what came before it is kept and the
                // read says it is partial rather than counting itself whole.
                pageFailed = true;
                continue;
            }

            var (product, malformed) = ReadJsonLd(address, url, response.Body);
            if (malformed || product is null)
            {
                // The sitemap listed this as a product page. A page that does not parse, or that parses and states no
                // product at all, did not answer as the product page it was listed as - so the read is not clean.
                pageFailed = true;
            }

            if (product is not null)
            {
                products.Add(product);
            }
        }

        if (products.Count == 0)
        {
            // Every page the sitemap listed failed to yield a product: a shop we could not read, not an empty catalogue.
            throw new StoreSourceException(Platform, $"صفحات المنتجات في {address.Host} مردّتش بأي منتج، فمش قادرين نقرا المتجر.");
        }

        var title = await StoreSignals.TitleAsync(_http, address, cancellationToken).ConfigureAwait(false);
        var note = await StoreSignals.AgentNoteAsync(_http, address, cancellationToken).ConfigureAwait(false);

        return new StoreCatalogue
        {
            Address = address,
            Platform = Platform,
            Title = title,
            Products = products,
            PagesRead = urls.Count,
            Notice = (sitemapCapReached
                    ? SourceNotice.Partial(
                        SourceStopReason.PageCap,
                        urls.Count,
                        products.Count,
                        MaxProducts,
                        detail: $"اتقريت {sitemapsRead} خرائط موقع من أصل أكتر، والحد هو اللي وقّفنا")
                    : SourceNotice.For(
                        urls.Count,
                        products.Count,
                        MaxProducts,
                        MaxProducts,
                        ranOut: !capped,
                        pageFailed: pageFailed,
                        detail: "صفحة منتج مش رجعت"))
                with
            {
                // How many sitemaps the read had to open, and whether the child cap ended it: a shop behind an index is
                // read through several files, and a reviewer needs to see that rather than guess it.
                SitemapsRead = sitemapsRead,
                SitemapCapReached = sitemapCapReached,
            },
            AgentDirectedNote = note,
        };
    }

    private async Task<(List<string> Urls, int SitemapsRead, bool SitemapCapReached)> ProductUrlsAsync(
        StoreAddress address,
        CancellationToken cancellationToken)
    {
        foreach (var path in new[] { "/sitemap.xml", "/sitemap_index.xml", "/sitemap-products.xml" })
        {
            var response = await _http.GetAsync(address.At(path), null, cancellationToken).ConfigureAwait(false);
            if (response is not { IsSuccess: true })
            {
                continue;
            }

            // A sitemap is XML, so a query string in a child URL arrives as `&amp;`. Decoding it is what makes the child
            // address the one the shop will answer: a real index lists `sitemap_products_1.xml?from=...&amp;to=...`.
            var locations = Location().Matches(response.Body)
                .Select(match => System.Net.WebUtility.HtmlDecode(match.Groups[1].Value.Trim()))
                .ToList();

            var found = locations
                .Where(IsProductLike)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (found.Count > 0)
            {
                return (found, 1, false);
            }

            // No product pages here, but sitemaps: this is an index, which is the shape most shops use. Follow one level of
            // it, because a shop whose products live behind an index is not an empty shop.
            var children = locations
                .Where(IsSitemapLike)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (children.Count == 0)
            {
                continue;
            }

            var products = new List<string>();
            var read = 1;
            var capReached = false;

            foreach (var child in children)
            {
                if (read > MaxChildSitemaps)
                {
                    capReached = true;
                    break;
                }

                read++;

                var childResponse = await _http.GetAsync(child, null, cancellationToken).ConfigureAwait(false);
                if (childResponse is not { IsSuccess: true })
                {
                    continue;
                }

                products.AddRange(Location().Matches(childResponse.Body)
                    .Select(match => System.Net.WebUtility.HtmlDecode(match.Groups[1].Value.Trim()))
                    .Where(IsProductLike));
            }

            var distinct = products.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (distinct.Count > 0)
            {
                return (distinct, read, capReached);
            }
        }

        return ([], 0, false);
    }

    /// <summary>
    /// A child of a sitemap index: another sitemap, whatever it is called. It is not enough to require the URL to end in
    /// `.xml`: a real shop's index points at `sitemap_products_1.xml?from=...&amp;to=...`, and the query string is what the
    /// first version of this rule missed, so two real shops still read as empty.
    /// </summary>
    private static bool IsSitemapLike(string url) =>
        url.Contains("sitemap", StringComparison.OrdinalIgnoreCase)
        && url.Contains(".xml", StringComparison.OrdinalIgnoreCase);

    private static bool IsProductLike(string url) =>
        url.Contains("/p/", StringComparison.OrdinalIgnoreCase)
        || url.Contains("/product/", StringComparison.OrdinalIgnoreCase)
        || url.Contains("/products/", StringComparison.OrdinalIgnoreCase)
        || url.Contains("/item/", StringComparison.OrdinalIgnoreCase);

    private static (StoreProduct? Product, bool Malformed) ReadJsonLd(StoreAddress address, string url, string html)
    {
        var malformed = false;

        foreach (Match match in JsonLd().Matches(html))
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(match.Groups[1].Value);
            }
            catch (JsonException)
            {
                malformed = true;
                continue;
            }

            using (document)
            {
                foreach (var node in Nodes(document.RootElement))
                {
                    if (!IsProduct(node))
                    {
                        continue;
                    }

                    var (price, currency, availability) = Offer(node);

                    return (new StoreProduct
                    {
                        ExternalId = Text(node, "sku") ?? Text(node, "productID") ?? Text(node, "@id") ?? url,
                        Url = Text(node, "url") ?? url,
                        Name = Text(node, "name"),
                        Sku = Text(node, "sku"),
                        Quantity = null,
                        // A price with no currency keeps its amount and carries no currency: Money allows a null one for
                        // exactly this case, and labelling it EGP would put Egyptian pounds on a dollar figure.
                        Price = price is null ? null : new Money(price.Value, currency),
                        ImageUrl = Image(node),
                        Category = Text(node, "category"),
                        Availability = availability is null ? null : availability.Contains("InStock", StringComparison.OrdinalIgnoreCase) ? "متوفر" : "غير متوفر",
                    }, false);
                }
            }
        }

        return (null, malformed);
    }

    /// <summary>
    /// The offer's price, currency and availability. `offers` is an object on some shops and an array on others - the array
    /// is the schema.org form Shopify emits, and reading only the object form is what left every product on a real shop with
    /// no price at all. An array may lead with a variant that states no price, so the first offer that states one is taken.
    /// </summary>
    private static (decimal? Price, string? Currency, string? Availability) Offer(JsonElement node)
    {
        if (!node.TryGetProperty("offers", out var offers))
        {
            return (null, null, null);
        }

        var candidates = offers.ValueKind switch
        {
            JsonValueKind.Object => [offers],
            JsonValueKind.Array => offers.EnumerateArray().Where(offer => offer.ValueKind == JsonValueKind.Object).ToArray(),
            _ => [],
        };

        foreach (var offer in candidates)
        {
            var price = Decimal(offer, "price") ?? Decimal(offer, "lowPrice");
            if (price is not null)
            {
                return (price, Text(offer, "priceCurrency") ?? Text(offer, "currency"), Text(offer, "availability"));
            }
        }

        // No offer states a price, so there is no price; the availability still travels.
        var stating = candidates.FirstOrDefault(offer => Text(offer, "availability") is not null);
        return (null, null, stating.ValueKind == JsonValueKind.Object ? Text(stating, "availability") : null);
    }

    private static IEnumerable<JsonElement> Nodes(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray())
            {
                yield return item;
            }

            yield break;
        }

        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("@graph", out var graph) && graph.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in graph.EnumerateArray())
            {
                yield return item;
            }

            yield break;
        }

        yield return root;
    }

    private static bool IsProduct(JsonElement node) =>
        node.ValueKind == JsonValueKind.Object
        && node.TryGetProperty("@type", out var type)
        && type.ValueKind == JsonValueKind.String
        && type.GetString() is { } text
        && (text.Equals("Product", StringComparison.OrdinalIgnoreCase) || text.Equals("ProductGroup", StringComparison.OrdinalIgnoreCase));

    private static string? Image(JsonElement node)
    {
        if (!node.TryGetProperty("image", out var image))
        {
            return null;
        }

        var url = image.ValueKind switch
        {
            JsonValueKind.String => image.GetString(),
            JsonValueKind.Array when image.GetArrayLength() > 0 => image[0].ValueKind == JsonValueKind.String ? image[0].GetString() : null,
            _ => null,
        };

        // A shop that states a placeholder has stated no picture. Attaching its "no image" graphic to the product would put a
        // grey rectangle in the pack as if it were the thing being sold, which is worse than an honest gap.
        return url is null || IsPlaceholder(url) ? null : url;
    }

    /// <summary>
    /// Whether a shop's image address is its own stand-in rather than a picture of the product. Shops name these plainly -
    /// a real one serves `.../no-image-2048-....gif` for products it has no photograph of.
    /// </summary>
    private static bool IsPlaceholder(string url) =>
        url.Contains("no-image", StringComparison.OrdinalIgnoreCase)
        || url.Contains("noimage", StringComparison.OrdinalIgnoreCase)
        || url.Contains("placeholder", StringComparison.OrdinalIgnoreCase);

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static decimal? Decimal(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDecimal(),
            JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
    }

    [GeneratedRegex(@"<loc>\s*(.*?)\s*</loc>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex Location();

    [GeneratedRegex(@"<script[^>]+application/ld\+json[^>]*>(.*?)</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex JsonLd();
}
