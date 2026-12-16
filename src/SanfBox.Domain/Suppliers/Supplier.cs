using System.Globalization;

namespace SanfBox.Domain.Suppliers;

/// <summary>
/// What kind of thing a source is. A supplier can have several: the same shop may publish a channel, a
/// website and a price list, and the plan's manual vendor has no online source at all.
/// </summary>
public enum SourceKind
{
    TelegramChannel,
    Website,

    /// <summary>A file the supplier sent: a price list, a spreadsheet, a catalogue.</summary>
    DirectFile,

    /// <summary>A record an operator typed in, for a supplier with nothing online.</summary>
    Manual,
}

/// <summary>
/// How far a source may be used. A proposed source is one a user suggested or an operator found and has not
/// qualified yet: it stays private to the account that proposed it until someone qualifies it, and a denied
/// source is never read again.
/// </summary>
public enum SourceStatus
{
    Proposed,
    Qualified,
    Denied,
    Paused,
}

/// <summary>Whether a supplier is visible in the public directory. Hidden is not deleted.</summary>
public enum SupplierVisibility
{
    Hidden,
    Visible,
}

/// <summary>One source of one supplier: what it is, where it is, and how far it may be used.</summary>
public sealed record SupplierSource(
    SourceKind Kind,
    string Value,
    SourceStatus Status,
    string? ProposedBy,
    DateTimeOffset? QualifiedAt)
{
    /// <summary>
    /// True when a build may read this source on behalf of the given account. A qualified source is readable
    /// by anyone who may use the supplier; a proposed one only by the account that proposed it.
    /// </summary>
    public bool ReadableBy(string? accountId) => Status switch
    {
        SourceStatus.Qualified => true,
        SourceStatus.Proposed => accountId is { Length: > 0 }
            && string.Equals(ProposedBy, accountId, StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>The key that decides whether two sources are the same source, whatever way it was typed.</summary>
    public string IdentityKey => SourceIdentity.Key(Kind, Value);
}

/// <summary>
/// One supplier, with every source it has. Identity is the supplier, not the source: two handles that lead to
/// the same shop are one supplier with two sources, which is what keeps the directory from listing it twice.
/// </summary>
public sealed record Supplier(
    string Id,
    string Title,
    SupplierVisibility Visibility,
    IReadOnlyList<SupplierSource> Sources,
    IReadOnlyList<string> Tags,
    string? Category,
    string? Geography)
{
    /// <summary>True when the supplier may appear in the public directory at all.</summary>
    public bool InDirectory => Visibility == SupplierVisibility.Visible;

    /// <summary>
    /// The sources a build may read for this account. A hidden supplier has none: hiding is enforced here as
    /// well as at the endpoint, because a control that only exists on the screen is not a control.
    /// </summary>
    /// <remarks>
    /// Fails closed: only an explicitly visible supplier is readable. A value that is not one of the two known
    /// visibilities - a number from a hand-written request, a row written by an older build - is not visible.
    /// </remarks>
    public IEnumerable<SupplierSource> ReadableSources(string? accountId) =>
        Visibility == SupplierVisibility.Visible
            ? Sources.Where(source => source.ReadableBy(accountId))
            : [];

    /// <summary>True when any source may be read for this account: what a build checks before it starts.</summary>
    public bool UsableBy(string? accountId) => ReadableSources(accountId).Any();

    /// <summary>True when the supplier has nothing online: an operator-typed vendor, which is allowed.</summary>
    public bool IsManualOnly => Sources.Count > 0 && Sources.All(source => source.Kind == SourceKind.Manual);
}

/// <summary>
/// What makes two suppliers the same supplier. A handle typed with an @, as a t.me link or in capitals is one
/// handle; a website typed with or without a scheme, www or a trailing slash is one website.
/// </summary>
public static class SourceIdentity
{
    /// <summary>The identity key for one source value. Empty when the value carries nothing usable.</summary>
    public static string Key(SourceKind kind, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var text = value.Trim();
        var normalised = kind switch
        {
            SourceKind.TelegramChannel => Telegram(text),
            SourceKind.Website => Website(text),
            SourceKind.DirectFile => text.ToLowerInvariant(),
            SourceKind.Manual => text.ToLowerInvariant(),
            _ => text.ToLowerInvariant(),
        };

        // The kind is part of the identity. A channel called "shop" and a typed record called "shop" are two
        // different sources, and a key without the kind in it would make one answer for the other.
        return normalised.Length == 0 ? string.Empty : KindPrefix(kind) + normalised;
    }

    /// <summary>
    /// The identity key of a channel somebody typed, parsed by the same parser the build uses to read that channel.
    /// Answers false when the input is not a channel at all, so a caller cannot mistake "this is not a channel" for
    /// "the directory does not know this channel" - which is the difference between refusing and starting a build.
    /// </summary>
    public static bool TryChannelKey(string? raw, out string key, out string? reason)
    {
        key = string.Empty;
        if (!Channels.ChannelHandle.TryCreate(raw, out var handle, out reason))
        {
            return false;
        }

        key = Key(SourceKind.TelegramChannel, handle.Value);
        return true;
    }

    /// <summary>
    /// The identity key of a store address somebody typed, parsed by the same parser the store adapters use.
    /// Answers false when the input is not an address, for the same reason as <see cref="TryChannelKey"/>.
    /// </summary>
    public static bool TryWebsiteKey(string? raw, out string key, out string? reason)
    {
        key = string.Empty;
        if (!Sources.StoreAddress.TryCreate(raw, out _, out reason))
        {
            return false;
        }

        // The key comes from the one canonical function, not from the address parsed here: the same function a source
        // is written with, so a build and a write cannot disagree about what a website is.
        key = Key(SourceKind.Website, raw);
        return true;
    }

    /// <summary>The supplier identity of a set of sources: the smallest value, so it does not depend on order.</summary>
    public static string SupplierKey(IEnumerable<SupplierSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var values = sources
            .Select(source => ValueOf(source.IdentityKey))
            .Where(value => value.Length > 0)
            .Order(StringComparer.Ordinal)
            .ToList();
        return values.Count == 0 ? string.Empty : values[0];
    }

    /// <summary>The kind part of an identity key, which is what keeps two kinds apart.</summary>
    public static string KindOf(string identityKey)
    {
        var colon = identityKey.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? string.Empty : identityKey[..colon];
    }

    /// <summary>The value part of an identity key.</summary>
    public static string ValueOf(string identityKey)
    {
        var colon = identityKey.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? identityKey : identityKey[(colon + 1)..];
    }

    private static string KindPrefix(SourceKind kind) => kind switch
    {
        SourceKind.TelegramChannel => "telegram:",
        SourceKind.Website => "website:",
        SourceKind.DirectFile => "file:",
        SourceKind.Manual => "manual:",
        _ => "other:",
    };

    private static string Telegram(string text)
    {
        var handle = text.ToLowerInvariant();
        foreach (var prefix in new[] { "https://t.me/", "http://t.me/", "t.me/", "https://telegram.me/", "telegram.me/" })
        {
            if (handle.StartsWith(prefix, StringComparison.Ordinal))
            {
                handle = handle[prefix.Length..];
                break;
            }
        }

        // The preview form (/s/) is the same channel as the channel itself.
        if (handle.StartsWith("s/", StringComparison.Ordinal))
        {
            handle = handle[2..];
        }

        // A link to one post is the same channel as the channel itself.
        var slash = handle.IndexOf('/', StringComparison.Ordinal);
        if (slash >= 0)
        {
            handle = handle[..slash];
        }

        return handle.TrimStart('@').Trim();
    }

    /// <summary>
    /// One website, one identity, from every spelling a person or a build can produce. Parsed by the same address
    /// parser the store adapters use, so the key a source is written with and the key a build looks up cannot differ.
    /// A non-default port is part of the identity - a shop on :8443 is not the shop on :443 - and a default or absent
    /// port is not.
    /// </summary>
    private static string Website(string text)
    {
        if (Sources.StoreAddress.TryCreate(text, out var address, out _))
        {
            var port = address.Uri.IsDefaultPort ? string.Empty : ":" + address.Uri.Port.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return (address.Host + port).ToLowerInvariant();
        }

        return WebsiteFallback(text);
    }

    private static string WebsiteFallback(string text)
    {
        var address = text.ToLowerInvariant();
        foreach (var prefix in new[] { "https://", "http://" })
        {
            if (address.StartsWith(prefix, StringComparison.Ordinal))
            {
                address = address[prefix.Length..];
                break;
            }
        }

        if (address.StartsWith("www.", StringComparison.Ordinal))
        {
            address = address[4..];
        }

        var stop = address.IndexOfAny(['/', '?', '#']);
        if (stop >= 0)
        {
            address = address[..stop];
        }

        return address.TrimEnd('.');
    }

    /// <summary>Normalises a title for comparison, so two spellings of one shop can be spotted.</summary>
    public static string TitleKey(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return string.Empty;
        }

        var collapsed = string.Join(
            ' ',
            title.Trim().ToLowerInvariant()
                .Replace("أ", "ا", StringComparison.Ordinal)
                .Replace("إ", "ا", StringComparison.Ordinal)
                .Replace("آ", "ا", StringComparison.Ordinal)
                .Replace("ى", "ي", StringComparison.Ordinal)
                .Replace("ة", "ه", StringComparison.Ordinal)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries));

        return collapsed;
    }

    /// <summary>The date a source was qualified, written the same way everywhere it is shown.</summary>
    public static string QualifiedDate(DateTimeOffset? at) =>
        at is null ? "—" : at.Value.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
