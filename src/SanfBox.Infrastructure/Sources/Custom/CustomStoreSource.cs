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

    private readonly IStoreHttp _http;

    public CustomStoreSource(IStoreHttp http) => _http = http;

    public StorePlatform Platform => StorePlatform.Custom;

    public async Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);

        var urls = await ProductUrlsAsync(address, cancellationToken).ConfigureAwait(false);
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
            Notice = SourceNotice.For(urls.Count, products.Count, MaxProducts, MaxProducts, ranOut: !capped, pageFailed: pageFailed, detail: "صفحة منتج مش رجعت"),
            AgentDirectedNote = note,
        };
    }

    private async Task<List<string>> ProductUrlsAsync(StoreAddress address, CancellationToken cancellationToken)
    {
        foreach (var path in new[] { "/sitemap.xml", "/sitemap_index.xml", "/sitemap-products.xml" })
        {
            var response = await _http.GetAsync(address.At(path), null, cancellationToken).ConfigureAwait(false);
            if (response is not { IsSuccess: true })
            {
                continue;
            }

            var found = Location().Matches(response.Body)
                .Select(match => match.Groups[1].Value.Trim())
                .Where(IsProductLike)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (found.Count > 0)
            {
                return found;
            }
        }

        return [];
    }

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

                    var offers = node.TryGetProperty("offers", out var offer) ? offer : default;
                    var price = offers.ValueKind == JsonValueKind.Object ? Decimal(offers, "price") : null;
                    var currency = offers.ValueKind == JsonValueKind.Object ? Text(offers, "currency") ?? Text(offers, "priceCurrency") : null;
                    var availability = offers.ValueKind == JsonValueKind.Object ? Text(offers, "availability") : null;

                    return (new StoreProduct
                    {
                        ExternalId = Text(node, "sku") ?? Text(node, "productID") ?? Text(node, "@id") ?? url,
                        Url = Text(node, "url") ?? url,
                        Name = Text(node, "name"),
                        Sku = Text(node, "sku"),
                        Quantity = null,
                        Price = price is null ? null : new Money(price.Value, currency ?? "EGP"),
                        ImageUrl = Image(node),
                        Category = Text(node, "category"),
                        Availability = availability is null ? null : availability.Contains("InStock", StringComparison.OrdinalIgnoreCase) ? "متوفر" : "غير متوفر",
                    }, false);
                }
            }
        }

        return (null, malformed);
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

        return image.ValueKind switch
        {
            JsonValueKind.String => image.GetString(),
            JsonValueKind.Array when image.GetArrayLength() > 0 => image[0].ValueKind == JsonValueKind.String ? image[0].GetString() : null,
            _ => null,
        };
    }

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
