using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using SanfBox.Application.Ports;
using SanfBox.Domain.Sources;

namespace SanfBox.Infrastructure.Sources;

/// <summary>Two things every adapter needs from the shop's own pages: its name, and whether it talks to agents.</summary>
public static partial class StoreSignals
{
    /// <summary>The shop's own name from its home page title, falling back to the host.</summary>
    public static async Task<string> TitleAsync(IStoreHttp http, StoreAddress address, CancellationToken cancellationToken)
    {
        var response = await http.GetAsync(address.Origin + "/", null, cancellationToken).ConfigureAwait(false);
        if (response is not { IsSuccess: true })
        {
            return address.Display;
        }

        var match = TitleTag().Match(response.Body);
        if (!match.Success)
        {
            return address.Display;
        }

        var title = WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
        // Shop titles usually end with the platform's own suffix; the first segment is the shop.
        var cut = title.Split(['|', '–', '—'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return cut.Length > 0 && cut[0].Length >= 2 ? cut[0] : title;
    }

    /// <summary>
    /// The note a reviewer sees when the shop's robots.txt or home page carries text aimed at agents.
    /// The text is only ever described, never followed.
    /// </summary>
    public static async Task<string?> AgentNoteAsync(IStoreHttp http, StoreAddress address, CancellationToken cancellationToken)
    {
        var robots = await http.GetAsync(address.Origin + "/robots.txt", null, cancellationToken).ConfigureAwait(false);
        var home = await http.GetAsync(address.Origin + "/", null, cancellationToken).ConfigureAwait(false);

        var found = AgentDirectedContent.Detect(robots?.Body);
        return found ?? AgentDirectedContent.Detect(home?.Body is { } html ? WithoutScripts(html) : null);
    }

    /// <summary>
    /// Page text with its scripts and styles removed. A shop's JavaScript bundle carries words like
    /// "agent" and "profile" without the shop ever addressing an agent, and that is not a finding.
    /// </summary>
    public static string WithoutScripts(string html) =>
        ScriptOrStyle().Replace(html, " ");

    /// <summary>A shop's own name and currency, from the endpoint a Shopify shop publishes for it.</summary>
    public static async Task<(string? Name, string? Currency)> ShopifyMetadataAsync(
        IStoreHttp http,
        StoreAddress address,
        CancellationToken cancellationToken)
    {
        string? name = null;
        string? currency = null;

        var meta = await http.GetAsync(address.At("/meta.json"), null, cancellationToken).ConfigureAwait(false);
        if (meta is { IsSuccess: true })
        {
            try
            {
                using var document = JsonDocument.Parse(meta.Body);
                name = document.RootElement.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() : null;
                currency = document.RootElement.TryGetProperty("currency", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
            }
            catch (JsonException)
            {
                name = null;
            }
        }

        if (currency is null)
        {
            // A second place the shop states it, for shops that do not serve meta.json.
            var cart = await http.GetAsync(address.At("/cart.js"), null, cancellationToken).ConfigureAwait(false);
            if (cart is { IsSuccess: true })
            {
                try
                {
                    using var document = JsonDocument.Parse(cart.Body);
                    currency = document.RootElement.TryGetProperty("currency", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
                }
                catch (JsonException)
                {
                    currency = null;
                }
            }
        }

        return (name, currency?.ToUpperInvariant());
    }

    [GeneratedRegex(@"<script\b.*?</script>|<style\b.*?</style>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex ScriptOrStyle();

    [GeneratedRegex(@"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex TitleTag();
}
