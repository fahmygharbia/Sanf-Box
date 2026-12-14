namespace SanfBox.Domain.Sources;

/// <summary>
/// A shop's public address, normalised from whatever the person pasted: a bare host, a host with a
/// path and a locale, or a full link. Construction goes through <see cref="TryCreate"/>.
/// </summary>
public sealed record StoreAddress
{
    private StoreAddress(Uri uri) => Uri = uri;

    public Uri Uri { get; }

    public string Host => Uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? Uri.Host[4..] : Uri.Host;

    /// <summary>Scheme and host only: every path an adapter builds hangs off this.</summary>
    public string Origin => Uri.Scheme + "://" + Uri.Authority;

    public string Display => Host;

    public static bool TryCreate(string? input, out StoreAddress address, out string? reason)
    {
        address = null!;
        reason = null;

        var text = input?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            reason = "Paste the shop's link, like https://getpalma.com.";
            return false;
        }

        if (!text.Contains('.', StringComparison.Ordinal))
        {
            reason = "That does not look like a website address.";
            return false;
        }

        var hasScheme = text.Contains("://", StringComparison.Ordinal);
        if (hasScheme
            && !text.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            reason = "Only a web address opens a shop.";
            return false;
        }

        if (!hasScheme)
        {
            text = "https://" + text;
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrEmpty(uri.Host))
        {
            reason = "That link cannot be opened as a website.";
            return false;
        }

        // The address is kept as the person pasted it, minus any path: a shop that only answers on
        // www must still answer, so the host is not rewritten here.
        address = new StoreAddress(new Uri(uri.GetLeftPart(UriPartial.Authority)));
        return true;
    }

    /// <summary>An absolute address for a path on this shop, whether the adapter built it with a slash or not.</summary>
    public string At(string path) => Origin + (path.StartsWith('/') ? path : "/" + path);
}
