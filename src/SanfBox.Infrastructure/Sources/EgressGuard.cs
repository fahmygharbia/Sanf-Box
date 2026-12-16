using System.Net;
using System.Net.Sockets;

namespace SanfBox.Infrastructure.Sources;

/// <summary>
/// What this tool is allowed to fetch. A shop address comes from a person typing it, and a redirect comes
/// from whatever answered, so neither is trusted: an address that points at this machine, at a private
/// network or at a cloud metadata endpoint is refused before any request is made.
/// </summary>
public static class EgressGuard
{
    /// <summary>How many redirects are followed. Each one is checked like a fresh address.</summary>
    public const int MaxRedirects = 3;

    /// <summary>Largest body read from a source. A shop page larger than this is not a shop page.</summary>
    public const int MaxBodyBytes = 8 * 1024 * 1024;

    private static readonly string[] RefusedHostSuffixes =
    [
        ".localhost",
        ".local",
        ".internal",
        ".home.arpa",
    ];

    private static readonly string[] RefusedHosts =
    [
        "localhost",
        "metadata",
        "metadata.google.internal",
        "instance-data",
    ];

    /// <summary>
    /// The reason this address may not be fetched, or null when it may. The scheme and the literal host are
    /// checked here; a name is resolved separately by <see cref="RefuseAsync"/>.
    /// </summary>
    public static string? Refuse(Uri address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
        {
            return "العنوان لازم يبدأ بـ http أو https.";
        }

        var host = address.Host;
        if (string.IsNullOrWhiteSpace(host))
        {
            return "العنوان مفيهوش اسم موقع.";
        }

        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal))
        {
            return IsRefused(literal) ? RefusedAddress : null;
        }

        var name = host.TrimEnd('.').ToLowerInvariant();
        if (RefusedHosts.Contains(name) || RefusedHostSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal)))
        {
            return "العنوان ده بيشاور على الشبكة الداخلية، ومش بنجيب منه.";
        }

        // A single label is a machine on the local network, never a shop on the internet.
        if (!name.Contains('.', StringComparison.Ordinal))
        {
            return "العنوان ده اسم جهاز محلي، ومش بنجيب منه.";
        }

        return null;
    }

    /// <summary>
    /// The reason this address may not be fetched, after resolving its name. Every address the name resolves
    /// to is checked, so a public name cannot point at a private address.
    /// </summary>
    public static async Task<string?> RefuseAsync(Uri address, CancellationToken cancellationToken)
    {
        var reason = Refuse(address);
        if (reason is not null)
        {
            return reason;
        }

        if (IPAddress.TryParse(address.Host.Trim('[', ']'), out _))
        {
            return null;
        }

        IPAddress[] resolved;
        try
        {
            resolved = await Dns.GetHostAddressesAsync(address.DnsSafeHost, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is SocketException or ArgumentException)
        {
            // A name that could not be looked up was never checked, so it is refused. Answering "allowed" here
            // is what lets a name that resolves one way now and another way at connect time get through.
            return "معرفناش نترجم اسم الموقع ده، فمش بنجيب منه.";
        }

        if (resolved.Length == 0)
        {
            return "معرفناش نترجم اسم الموقع ده، فمش بنجيب منه.";
        }

        return resolved.Length > 0 && resolved.Any(IsRefused) ? RefusedAddress : null;
    }

    /// <summary>True for an address inside this machine, a private network, or a cloud metadata range.</summary>
    public static bool IsRefused(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // fc00::/7 unique local, fe80::/10 link local, ff00::/8 multicast.
            var bytes = address.GetAddressBytes();
            return (bytes[0] & 0xFE) == 0xFC
                || (bytes[0] == 0xFE && (bytes[1] & 0xC0) == 0x80)
                || bytes[0] == 0xFF
                || address.IsIPv6LinkLocal
                || address.IsIPv6SiteLocal;
        }

        var v4 = address.GetAddressBytes();
        return v4[0] switch
        {
            0 => true,                                        // 0.0.0.0/8
            10 => true,                                       // 10/8
            127 => true,                                      // loopback
            169 when v4[1] == 254 => true,                    // link local, including cloud metadata
            172 when v4[1] >= 16 && v4[1] <= 31 => true,      // 172.16/12
            192 when v4[1] == 168 => true,                    // 192.168/16
            192 when v4[1] == 0 && v4[2] == 0 => true,        // 192.0.0/24
            198 when v4[1] >= 18 && v4[1] <= 19 => true,      // 198.18/15 benchmarking
            100 when v4[1] >= 64 && v4[1] <= 127 => true,     // 100.64/10 carrier grade NAT
            >= 224 => true,                                   // multicast, reserved, broadcast
            _ => false,
        };
    }

    private const string RefusedAddress = "العنوان ده بيشاور على شبكة داخلية، ومش بنجيب منه.";
}
