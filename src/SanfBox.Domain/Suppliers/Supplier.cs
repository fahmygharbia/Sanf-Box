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

    /// <summary>
    /// Its authorization ran out at <see cref="SupplierSource.ExpiresAt"/>. Expiry is not a refusal: the source was
    /// allowed and the permission ended, so renewing it makes it readable again without anybody having to undo anything.
    /// </summary>
    Expired,

    /// <summary>
    /// Withdrawn by whoever could authorize it. This is a separate event from expiry, and nothing in the system puts a
    /// revoked source back: only a person can, and only by saying so.
    /// </summary>
    Revoked,
}

/// <summary>
/// What may be done to a source's authorization. The one rule here is that revocation is a separate event: nothing in
/// this system moves a revoked source back on its own, so leaving <see cref="SourceStatus.Revoked"/> takes a deliberate
/// re-authorization that says so, while every other move - qualifying, denying, pausing, renewing an expiry - is the
/// ordinary admin act.
/// </summary>
public static class SourceAuthorization
{
    /// <summary>True when this move is allowed. <paramref name="reauthorising"/> is the caller saying it means to.</summary>
    public static bool MayMoveTo(SourceStatus from, SourceStatus to, bool reauthorising) =>
        from != SourceStatus.Revoked || reauthorising || to == SourceStatus.Revoked;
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
    DateTimeOffset? QualifiedAt,
    DateTimeOffset? ExpiresAt = null)
{
    /// <summary>
    /// The status as of a moment. Expiry is read from the clock rather than written into the row, so a source that ran
    /// out is expired on every surface at the same instant, with no job to run and nothing to get out of step. A
    /// recorded <see cref="SourceStatus.Expired"/> stays expired; a revoked source stays revoked whatever the date.
    /// </summary>
    public SourceStatus StateAt(DateTimeOffset now) => Status switch
    {
        SourceStatus.Revoked => SourceStatus.Revoked,
        SourceStatus.Expired => SourceStatus.Expired,

        // Compared at the precision a stored end date keeps: a clock value carrying a digit the database never stored
        // would otherwise decide the boundary on a tick that does not exist.
        _ => ExpiresAt is { } expiresAt && expiresAt <= StoredMoment.Of(now) ? SourceStatus.Expired : Status,
    };

    /// <summary>
    /// True when a build may read this source on behalf of the given account at the given moment. A qualified source is
    /// readable by anyone who may use the supplier until it expires; a proposed one only by the account that proposed it.
    /// </summary>
    public bool ReadableBy(string? accountId, DateTimeOffset now) => StateAt(now) switch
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
    public IEnumerable<SupplierSource> ReadableSources(string? accountId, DateTimeOffset now) =>
        Visibility == SupplierVisibility.Visible
            ? Sources.Where(source => source.ReadableBy(accountId, now))
            : [];

    /// <summary>True when any source may be read for this account: what a build checks before it starts.</summary>
    public bool UsableBy(string? accountId, DateTimeOffset now) => ReadableSources(accountId, now).Any();

    /// <summary>True when the supplier has nothing online: an operator-typed vendor, which is allowed.</summary>
    public bool IsManualOnly => Sources.Count > 0 && Sources.All(source => source.Kind == SourceKind.Manual);
}

/// <summary>
/// The one reading of "somebody withdrew this supplier", for every surface that exposes its rows: a recorded visibility
/// that is not <see cref="SupplierVisibility.Visible"/> means the supplier is hidden, and nothing recorded at all means
/// nobody has hidden it.
/// </summary>
/// <remarks>
/// The last clause is what keeps this rule apart from <see cref="Supplier.InDirectory"/>, and the difference is deliberate.
/// The public directory lists only what an operator made visible, so a supplier the directory has never filed is absent
/// from it; the account's own catalogue drops only what somebody withdrew, so a supplier imported before the directory
/// existed stays in it. Two questions with two answers, and this is the one the catalogue search, its counts and the
/// publish route ask.
/// </remarks>
public static class SupplierExposure
{
    public static bool Withdrawn(SupplierVisibility? recorded) =>
        recorded is { } visibility && visibility != SupplierVisibility.Visible;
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
            // The channel parser the build uses decides what a channel is called, so the key a source is written with
            // and the key a build looks up cannot differ. The older text-level normalisation stays as the answer for
            // input the parser refuses, which still needs a key rather than an empty one.
            SourceKind.TelegramChannel => Channels.ChannelHandle.TryCreate(text, out var handle, out _)
                ? handle.Value
                : Telegram(text),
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
    /// What a source's value is written as, from whatever way it was typed: a channel handle without the at-sign it was
    /// typed with, a shop's origin, and a trimmed record. The stored value and the identity key come from this one call,
    /// so a value typed as "@shop" is stored as "shop" and cannot print as "@@shop" on a screen that adds the at-sign
    /// back for the reader, nor carry it into a manifest. Answers false when the text is not a source of that kind.
    /// </summary>
    public static bool TryCanonical(SourceKind kind, string? value, out string stored, out string? reason)
    {
        stored = string.Empty;
        reason = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            reason = "اكتب قيمة للمصدر.";
            return false;
        }

        switch (kind)
        {
            case SourceKind.TelegramChannel:
                if (!Channels.ChannelHandle.TryCreate(value, out var handle, out reason))
                {
                    return false;
                }

                stored = handle.Value;
                return true;

            case SourceKind.Website:
                if (!Sources.StoreAddress.TryCreate(value, out var address, out reason))
                {
                    return false;
                }

                stored = address.Origin;
                return true;

            default:
                stored = value.Trim();
                if (stored.Length == 0)
                {
                    reason = "اكتب قيمة للمصدر.";
                    return false;
                }

                return true;
        }
    }

    /// <summary>
    /// The stored value for a source read back out of the database. A row written before the value was canonicalised
    /// still holds what was typed; this answers the canonical value for it, and the typed text when it cannot be parsed,
    /// so a read never invents a value it cannot stand behind.
    /// </summary>
    public static string Canonical(SourceKind kind, string? value) =>
        TryCanonical(kind, value, out var stored, out _) ? stored : (value ?? string.Empty).Trim();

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
