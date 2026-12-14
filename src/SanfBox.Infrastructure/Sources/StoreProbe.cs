using System.Text.Json;
using SanfBox.Application.Ports;
using SanfBox.Domain.Sources;

namespace SanfBox.Infrastructure.Sources;

/// <summary>
/// Asks a shop the four questions that identify its platform, each on the platform's own public
/// endpoint and each accepted only when the answer is in that platform's own shape.
/// </summary>
public sealed class StoreProbe : IStoreProbe
{
    private readonly IStoreHttp _http;

    public StoreProbe(IStoreHttp http) => _http = http;

    public async Task<StoreProbes> ProbeAsync(StoreAddress address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.Host.EndsWith("myeasyorders.com", StringComparison.OrdinalIgnoreCase))
        {
            // Every EasyOrders shop lives on that host and its catalogue answers only with the shop's
            // own Origin, so the host itself is the identification.
            return new StoreProbes { EasyOrdersApi = true };
        }

        var zid = await AnswersAsync(address.At("/api/v1/products?page=1&page_size=1"), "results", cancellationToken).ConfigureAwait(false);
        var woo = await AnswersArrayAsync(address.At("/wp-json/wc/store/v1/products?per_page=1"), cancellationToken).ConfigureAwait(false);
        var shopify = await AnswersAsync(address.At("/products.json?limit=1"), "products", cancellationToken).ConfigureAwait(false);

        return new StoreProbes { ZidProducts = zid, WooStoreApi = woo, ShopifyProducts = shopify };
    }

    private async Task<bool> AnswersAsync(string url, string key, CancellationToken cancellationToken)
    {
        var response = await _http.GetAsync(url, null, cancellationToken).ConfigureAwait(false);
        if (response is not { IsSuccess: true } || response.Body.Length < 2)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(response.Body);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(key, out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private async Task<bool> AnswersArrayAsync(string url, CancellationToken cancellationToken)
    {
        var response = await _http.GetAsync(url, null, cancellationToken).ConfigureAwait(false);
        if (response is not { IsSuccess: true } || response.Body.Length < 2)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(response.Body);
            return document.RootElement.ValueKind == JsonValueKind.Array;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
