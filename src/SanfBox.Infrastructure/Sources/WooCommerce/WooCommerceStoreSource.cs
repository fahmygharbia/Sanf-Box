using System.Globalization;
using System.Text.Json;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Sources;

namespace SanfBox.Infrastructure.Sources.WooCommerce;

/// <summary>
/// A WooCommerce shop, read from its public Store API. Prices arrive in minor units and are divided by
/// the shop's own minor-unit exponent. Woo states a stock count only when it is low, so quantity is
/// carried only then and stays empty otherwise.
/// </summary>
public sealed class WooCommerceStoreSource : IStoreSource
{
    private const int PageSize = 100;
    private const int MaxPages = 400;
    private const int MaxProducts = 20000;

    private readonly IStoreHttp _http;

    public WooCommerceStoreSource(IStoreHttp http) => _http = http;

    public StorePlatform Platform => StorePlatform.WooCommerce;

    public async Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);

        var products = new List<StoreProduct>();
        var pages = 0;
        var ranOut = false;
        var pageFailed = false;

        for (var page = 1; page <= MaxPages; page++)
        {
            var url = address.At("/wp-json/wc/store/v1/products?per_page=" + PageSize.ToString(CultureInfo.InvariantCulture) + "&page=" + page.ToString(CultureInfo.InvariantCulture));
            var response = await _http.GetAsync(url, null, cancellationToken).ConfigureAwait(false);
            if (response is null || !response.IsSuccess)
            {
                if (page == 1)
                {
                    throw new StoreSourceException(Platform, $"المتجر {address.Host} مردّش على قائمة المنتجات.");
                }

                pageFailed = true;
                break;
            }

            using var document = SourceJson.TryParse(response.Body);
            if (document is null)
            {
                if (page == 1)
                {
                    throw new StoreSourceException(Platform, $"المتجر {address.Host} ردّ بشكل مش مفهوم على قائمة المنتجات.");
                }

                pageFailed = true;
                break;
            }

            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                if (page == 1)
                {
                    throw new StoreSourceException(Platform, $"المتجر {address.Host} ردّ بشكل مش مفهوم على قائمة المنتجات.");
                }

                pageFailed = true;
                break;
            }

            var onThisPage = document.RootElement.GetArrayLength();
            if (onThisPage == 0)
            {
                ranOut = true;
                break;
            }

            pages++;
            foreach (var product in document.RootElement.EnumerateArray())
            {
                products.Add(Map(address, product));
            }

            if (products.Count >= MaxProducts)
            {
                break;
            }

            var totalPages = response.Header("X-WP-TotalPages");
            if (int.TryParse(totalPages, NumberStyles.Integer, CultureInfo.InvariantCulture, out var last) && page >= last)
            {
                ranOut = true;
                break;
            }

            if (onThisPage < PageSize)
            {
                ranOut = true;
                break;
            }
        }

        var title = await StoreSignals.TitleAsync(_http, address, cancellationToken).ConfigureAwait(false);
        var note = await StoreSignals.AgentNoteAsync(_http, address, cancellationToken).ConfigureAwait(false);

        return new StoreCatalogue
        {
            Address = address,
            Platform = Platform,
            Title = title,
            Products = products,
            PagesRead = pages,
            Notice = SourceNotice.For(pages, products.Count, MaxPages, MaxProducts, ranOut, pageFailed, $"صفحة {pages + 1} مش رجعت"),
            AgentDirectedNote = note,
        };
    }

    private static StoreProduct Map(StoreAddress address, JsonElement product)
    {
        var (price, currency) = Price(product);
        var lowStock = product.TryGetProperty("low_stock_remaining", out var low) && low.ValueKind == JsonValueKind.Number
            ? low.GetInt32()
            : (int?)null;

        return new StoreProduct
        {
            ExternalId = Number(product, "id") ?? string.Empty,
            Url = Text(product, "permalink") ?? address.Origin,
            Name = Text(product, "name"),
            Sku = Text(product, "sku"),
            Quantity = lowStock,
            Price = price,
            ImageUrl = FirstImage(product),
            Category = FirstCategory(product),
            Availability = Text(product, "stock_availability"),
        };
    }

    private static (Money? Price, string Currency) Price(JsonElement product)
    {
        if (!product.TryGetProperty("prices", out var prices) || prices.ValueKind != JsonValueKind.Object)
        {
            return (null, "EGP");
        }

        var currency = Text(prices, "currency_code") ?? "EGP";
        var minor = prices.TryGetProperty("currency_minor_unit", out var unit) && unit.ValueKind == JsonValueKind.Number ? unit.GetInt32() : 2;
        var raw = Text(prices, "price");
        if (raw is null || !decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            return (null, currency);
        }

        return (new Money(amount / (decimal)Math.Pow(10, minor), currency), currency);
    }

    private static string? FirstImage(JsonElement product) =>
        product.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Array && images.GetArrayLength() > 0
            ? Text(images[0], "src")
            : null;

    private static string? FirstCategory(JsonElement product) =>
        product.TryGetProperty("categories", out var categories) && categories.ValueKind == JsonValueKind.Array && categories.GetArrayLength() > 0
            ? Text(categories[0], "name")
            : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static string? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetRawText() : null;
}
