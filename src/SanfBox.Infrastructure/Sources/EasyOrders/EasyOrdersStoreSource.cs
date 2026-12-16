using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Sources;

namespace SanfBox.Infrastructure.Sources.EasyOrders;

/// <summary>
/// An EasyOrders shop. Its catalogue answers only when the request carries the shop's own Origin, and
/// it states a stock count only for the products whose merchant turned stock tracking on, so quantity
/// is carried for those and left empty for the rest.
/// </summary>
public sealed class EasyOrdersStoreSource : IStoreSource
{
    private const int PageSize = 200;
    private const int MaxPages = 400;
    private const int MaxProducts = 20000;

    private readonly IStoreHttp _http;

    public EasyOrdersStoreSource(IStoreHttp http) => _http = http;

    public StorePlatform Platform => StorePlatform.EasyOrders;

    public async Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Origin"] = address.Origin,
            ["Referer"] = address.Origin + "/",
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        var products = new List<StoreProduct>();
        var pages = 0;
        var ranOut = false;
        var pageFailed = false;

        for (var page = 1; page <= MaxPages; page++)
        {
            var url = "https://api.easy-orders.net/api/v1/products?limit=" + PageSize.ToString(CultureInfo.InvariantCulture) + "&page=" + page.ToString(CultureInfo.InvariantCulture);
            var response = await _http.GetAsync(url, headers, cancellationToken).ConfigureAwait(false);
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

            var items = document.RootElement.ValueKind == JsonValueKind.Array
                ? document.RootElement
                : document.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array
                    ? data
                    : default;

            if (items.ValueKind != JsonValueKind.Array)
            {
                if (page == 1)
                {
                    throw new StoreSourceException(Platform, $"المتجر {address.Host} ردّ بشكل مش مفهوم على قائمة المنتجات.");
                }

                pageFailed = true;
                break;
            }

            if (items.GetArrayLength() == 0)
            {
                ranOut = true;
                break;
            }

            pages++;
            foreach (var product in items.EnumerateArray())
            {
                if (product.TryGetProperty("hidden", out var hidden) && hidden.ValueKind == JsonValueKind.True)
                {
                    continue;
                }

                products.Add(Map(address, product));
            }

            var totalPages = document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("totalPages", out var total) && total.ValueKind == JsonValueKind.Number
                    ? total.GetInt32()
                    : (int?)null;

            if (products.Count >= MaxProducts)
            {
                break;
            }

            if (totalPages is { } last && page >= last)
            {
                ranOut = true;
                break;
            }

            if (items.GetArrayLength() < PageSize)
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
        var tracksStock = product.TryGetProperty("track_stock", out var track) && track.ValueKind == JsonValueKind.True;
        var quantityHidden = product.TryGetProperty("is_quantity_hidden", out var hidden) && hidden.ValueKind == JsonValueKind.True;
        var quantity = tracksStock && !quantityHidden && product.TryGetProperty("quantity", out var qty) && qty.ValueKind == JsonValueKind.Number
            ? qty.GetInt32()
            : (int?)null;

        var sale = Decimal(product, "sale_price");
        var price = sale ?? Decimal(product, "price");
        var slug = Text(product, "slug");

        return new StoreProduct
        {
            ExternalId = Text(product, "id") ?? slug ?? string.Empty,
            Url = slug is null ? address.Origin : address.At("/products/" + slug),
            Name = Text(product, "name"),
            Sku = Text(product, "sku"),
            Quantity = quantity,
            Price = price is null ? null : new Money(price.Value, "EGP"),
            ImageUrl = Text(product, "thumb") ?? FirstImage(product),
            Availability = quantity is null ? null : quantity > 0 ? "متوفر" : "غير متوفر",
        };
    }

    private static string? FirstImage(JsonElement product) =>
        product.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Array && images.GetArrayLength() > 0
            ? images[0].ValueKind == JsonValueKind.String ? images[0].GetString() : null
            : null;

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            }
            : null;

    private static decimal? Decimal(JsonElement element, string name)
    {
        var text = Text(element, name);
        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
    }
}
