using System.Globalization;
using System.Text.Json;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Sources;

namespace SanfBox.Infrastructure.Sources.Shopify;

/// <summary>
/// A Shopify shop, read from its public products.json. The adapter walks the pages until the shop runs
/// out, so the caller receives the whole catalogue and never a page. Shopify publishes no stock count,
/// so quantity stays empty rather than guessed.
/// </summary>
public sealed class ShopifyStoreSource : IStoreSource
{
    private const int PageSize = 250;

    private readonly IStoreHttp _http;
    private readonly int _maxPages;
    private readonly int _maxProducts;

    public ShopifyStoreSource(IStoreHttp http, int maxPages = 400, int maxProducts = 20000)
    {
        _http = http;
        _maxPages = maxPages;
        _maxProducts = maxProducts;
    }

    public StorePlatform Platform => StorePlatform.Shopify;

    public async Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);

        // The shop states its own name and currency. Neither is guessed: if it says nothing, the
        // pack prints no currency at all.
        var (shopName, currency) = await StoreSignals.ShopifyMetadataAsync(_http, address, cancellationToken).ConfigureAwait(false);

        var products = new List<StoreProduct>();
        var pages = 0;
        var stop = SourceStopReason.RanOut;
        var ranOut = false;

        for (var page = 1; page <= _maxPages; page++)
        {
            var url = address.At("/products.json?limit=" + PageSize.ToString(CultureInfo.InvariantCulture) + "&page=" + page.ToString(CultureInfo.InvariantCulture));
            var response = await _http.GetAsync(url, null, cancellationToken).ConfigureAwait(false);
            if (response is null || !response.IsSuccess)
            {
                if (page == 1)
                {
                    throw new StoreSourceException(Platform, $"المتجر {address.Host} مردّش على قائمة المنتجات.");
                }

                // What came before this page is kept, and the read says it is partial rather than presenting itself as
                // the whole shop.
                stop = SourceStopReason.PageFailed;
                break;
            }

            var (shapeOk, read) = ReadPage(address, response.Body, products, currency);
            if (!shapeOk)
            {
                // A 200 with no products array is not a shop that ran out: it is a page that did not answer properly.
                if (page == 1)
                {
                    throw new StoreSourceException(Platform, $"المتجر {address.Host} ردّ بشكل مش مفهوم على قائمة المنتجات.");
                }

                stop = SourceStopReason.PageFailed;
                break;
            }

            if (read == 0)
            {
                // An explicit empty array is the shop saying it has no more.
                ranOut = true;
                break;
            }

            pages++;

            if (products.Count >= _maxProducts)
            {
                stop = SourceStopReason.ProductCap;
                break;
            }

            if (read < PageSize)
            {
                ranOut = true;
                break;
            }
        }

        if (!ranOut && stop == SourceStopReason.RanOut)
        {
            // The loop reached the page ceiling with every page full: there is more that was not read.
            stop = SourceStopReason.PageCap;
        }

        var notice = stop switch
        {
            SourceStopReason.RanOut => SourceNotice.Complete(pages, products.Count, _maxPages),
            SourceStopReason.PageCap => SourceNotice.Capped(stop, pages, products.Count, _maxPages),
            SourceStopReason.ProductCap => SourceNotice.Capped(stop, pages, products.Count, _maxPages, _maxProducts),
            _ => SourceNotice.Partial(stop, pages, products.Count, _maxPages, $"صفحة {pages + 1} مش رجعت"),
        };

        var title = shopName ?? await StoreSignals.TitleAsync(_http, address, cancellationToken).ConfigureAwait(false);
        var note = await StoreSignals.AgentNoteAsync(_http, address, cancellationToken).ConfigureAwait(false);

        return new StoreCatalogue
        {
            Address = address,
            Platform = Platform,
            Title = title,
            Products = products,
            PagesRead = pages,
            Notice = notice,
            AgentDirectedNote = note,
        };
    }

    /// <summary>
    /// One page. <c>ShapeOk</c> is false when the body has no products array at all, which is a different fact from an
    /// explicit empty array: only the empty array says the shop has no more.
    /// </summary>
    private (bool ShapeOk, int Count) ReadPage(StoreAddress address, string body, List<StoreProduct> into, string? currency)
    {
        using var document = SourceJson.TryParse(body);
        if (document is null || !document.RootElement.TryGetProperty("products", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return (false, 0);
        }

        var count = 0;
        foreach (var product in array.EnumerateArray())
        {
            count++;
            var handle = Text(product, "handle");
            var first = FirstVariant(product);
            var price = first is { } variant ? Decimal(variant, "price") : null;

            into.Add(new StoreProduct
            {
                ExternalId = Number(product, "id") ?? handle ?? string.Empty,
                Url = handle is null ? address.Origin : address.At("/products/" + handle),
                Name = Text(product, "title"),
                Sku = first is { } v ? Text(v, "sku") : null,
                Quantity = null,
                // A shop that did not state a currency has not told us the price is in EGP: it is null, not an empty code.
                Price = price is null ? null : new Money(price.Value, string.IsNullOrWhiteSpace(currency) ? null : currency),
                ImageUrl = FirstImage(product),
                Category = Text(product, "product_type"),
                Availability = first is { } avail && Bool(avail, "available") == true ? "متوفر" : "غير متوفر",
                UpdatedAt = Date(product, "updated_at"),
            });
        }

        return (true, count);
    }

    private static JsonElement? FirstVariant(JsonElement product) =>
        product.TryGetProperty("variants", out var variants) && variants.ValueKind == JsonValueKind.Array && variants.GetArrayLength() > 0
            ? variants[0]
            : null;

    private static string? FirstImage(JsonElement product) =>
        product.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Array && images.GetArrayLength() > 0
            ? Text(images[0], "src")
            : null;

    internal static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    internal static string? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.Number => value.GetRawText(),
                JsonValueKind.String => value.GetString(),
                _ => null,
            }
            : null;

    internal static decimal? Decimal(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : element.TryGetProperty(name, out var numeric) && numeric.ValueKind == JsonValueKind.Number
                    ? numeric.GetDecimal()
                    : null;

    internal static bool? Bool(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                _ => null,
            }
            : null;

    internal static DateTimeOffset? Date(JsonElement element, string name) =>
        Text(element, name) is { } text && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
            ? parsed
            : null;
}
