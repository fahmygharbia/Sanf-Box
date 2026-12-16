using System.Globalization;
using System.Text.Json;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Sources;

namespace SanfBox.Infrastructure.Sources.Zid;

/// <summary>
/// A Zid shop, read from its public /api/v1/products. Zid is the one platform that always publishes a
/// stock count, so quantity is carried here and nowhere else.
/// </summary>
public sealed class ZidStoreSource : IStoreSource
{
    private const int PageSize = 100;
    private const int MaxPages = 400;
    private const int MaxProducts = 20000;

    private readonly IStoreHttp _http;

    public ZidStoreSource(IStoreHttp http) => _http = http;

    public StorePlatform Platform => StorePlatform.Zid;

    public async Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);

        var products = new List<StoreProduct>();
        var pages = 0;
        var ranOut = false;
        var pageFailed = false;

        for (var page = 1; page <= MaxPages; page++)
        {
            var url = address.At("/api/v1/products?page=" + page.ToString(CultureInfo.InvariantCulture) + "&page_size=" + PageSize.ToString(CultureInfo.InvariantCulture));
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
                // Not JSON at all: a page that did not answer, not a shop with nothing left.
                if (page == 1)
                {
                    throw new StoreSourceException(Platform, $"المتجر {address.Host} ردّ بشكل مش مفهوم على قائمة المنتجات.");
                }

                pageFailed = true;
                break;
            }

            if (!document.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
            {
                // No results array at all: the page did not answer properly. Only an empty array means the shop is done.
                if (page == 1)
                {
                    throw new StoreSourceException(Platform, $"المتجر {address.Host} ردّ بشكل مش مفهوم على قائمة المنتجات.");
                }

                pageFailed = true;
                break;
            }

            var onThisPage = results.GetArrayLength();
            if (onThisPage == 0)
            {
                ranOut = true;
                break;
            }

            pages++;
            foreach (var product in results.EnumerateArray())
            {
                products.Add(Map(address, product));
            }

            if (products.Count >= MaxProducts)
            {
                break;
            }

            var pagesCount = Integer(document.RootElement, "pages_count");
            if (pagesCount is { } total && page >= total)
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
        var currency = Shopify.ShopifyStoreSource.Text(product, "currency") ?? "SAR";
        var price = Shopify.ShopifyStoreSource.Decimal(product, "effective_price")
            ?? Shopify.ShopifyStoreSource.Decimal(product, "sale_price")
            ?? Shopify.ShopifyStoreSource.Decimal(product, "price");

        var inStock = Shopify.ShopifyStoreSource.Bool(product, "in_stock");
        var quantity = Shopify.ShopifyStoreSource.Number(product, "quantity");

        return new StoreProduct
        {
            ExternalId = Shopify.ShopifyStoreSource.Number(product, "id") ?? string.Empty,
            Url = Shopify.ShopifyStoreSource.Text(product, "html_url")
                ?? (Shopify.ShopifyStoreSource.Text(product, "slug") is { } slug ? address.At("/products/" + slug) : address.Origin),
            Name = Shopify.ShopifyStoreSource.Text(product, "name"),
            Sku = Shopify.ShopifyStoreSource.Text(product, "sku"),
            Quantity = quantity is not null && int.TryParse(quantity, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : null,
            Price = price is null ? null : new Money(price.Value, currency),
            ImageUrl = Image(product),
            Category = FirstCategory(product),
            Availability = inStock switch { true => "متوفر", false => "غير متوفر", null => null },
            UpdatedAt = Shopify.ShopifyStoreSource.Date(product, "updated_at"),
        };
    }

    /// <summary>Zid states a picture as an object, so the address lives two levels in.</summary>
    private static string? Image(JsonElement product)
    {
        if (product.TryGetProperty("main_image", out var main))
        {
            if (main.ValueKind == JsonValueKind.String)
            {
                return main.GetString();
            }

            if (main.ValueKind == JsonValueKind.Object && main.TryGetProperty("image", out var sizes))
            {
                foreach (var name in new[] { "full_size", "medium", "thumbnail" })
                {
                    if (Shopify.ShopifyStoreSource.Text(sizes, name) is { } url)
                    {
                        return url;
                    }
                }
            }
        }

        if (product.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Array && images.GetArrayLength() > 0)
        {
            var first = images[0];
            if (first.ValueKind == JsonValueKind.String)
            {
                return first.GetString();
            }

            if (first.TryGetProperty("image", out var sizes) && Shopify.ShopifyStoreSource.Text(sizes, "full_size") is { } url)
            {
                return url;
            }
        }

        return null;
    }

    private static string? FirstCategory(JsonElement product) =>
        product.TryGetProperty("categories", out var categories) && categories.ValueKind == JsonValueKind.Array && categories.GetArrayLength() > 0
            ? Shopify.ShopifyStoreSource.Text(categories[0], "name")
            : null;

    private static int? Integer(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;
}
