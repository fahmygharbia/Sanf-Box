using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SanfBox.Application.Refresh;

/// <summary>
/// The identity of one cached reading. The plan asks for cache reuse scoped by source, grant, account, version, window and
/// config, and the rule that matters is that a key can only be equal when every one of those is equal: two accounts must
/// never share a cached reading, and a different window or configuration must not hit the same entry.
///
/// A missing account or scope is refused rather than keyed on as empty. An empty part in a cache key is the same mistake as
/// an empty supplier in the dedup key: it does not mean "unknown", it means "everybody", and the entries would collide.
/// </summary>
public static class CacheKey
{
    /// <summary>One cached reading's identity, as the parts that produced it.</summary>
    public static string For(string source, string account, string scope, string version, string window, string config)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(account);
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        ArgumentException.ThrowIfNullOrWhiteSpace(window);
        ArgumentException.ThrowIfNullOrWhiteSpace(config);

        // The parts are length-prefixed so that a value containing the separator cannot be made to look like two parts.
        var builder = new StringBuilder();
        foreach (var part in new[] { source, account, scope, version, window, config })
        {
            var trimmed = part.Trim();
            builder.Append(trimmed.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(trimmed);
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexString(hash, 0, 16).ToLowerInvariant();
    }
}
