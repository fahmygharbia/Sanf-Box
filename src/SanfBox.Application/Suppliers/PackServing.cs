using SanfBox.Domain.Suppliers;

namespace SanfBox.Application.Suppliers;

/// <summary>
/// Whether a stored pack may still be handed over. A pack is a copy of a source's rows taken at one moment, so serving it is
/// serving that source: if the source has since been denied, paused, expired or revoked, the file is a copy of something
/// nobody may read any more, and it is refused with a sentence rather than quietly delivered.
/// </summary>
/// <remarks>
/// One rule, asked by the download that serves a stored pack from the cache - the path a pack takes after a restart, and the
/// one that outlives the process that built it. The session-only archive and manifest routes read a pack this process still
/// holds and keep no source handle, so they are not checked here; the evidence names that gap rather than implying it is
/// closed. A pack whose source the directory has never heard of is not refused here: the directory only
/// knows sources somebody filed, and a build from before the directory existed has no entry to consult. Those stay scoped to
/// the account that built them, which is the owner check the download already makes, and that is a different guarantee from
/// this one - the evidence says which is which rather than letting this rule imply the other.
/// </remarks>
public static class PackServing
{
    /// <summary>
    /// Null when the pack may be served, or the sentence to answer with when it may not.
    /// <paramref name="entry"/> is the directory's record of the pack's source, or null when it has none.
    /// </summary>
    public static string? Refusal(DirectoryEntry? entry, string? accountId, DateTimeOffset now)
    {
        if (entry is null)
        {
            return null;
        }

        var supplier = entry.ToSupplier();
        if (supplier.UsableBy(accountId, now))
        {
            return null;
        }

        return "المصدر اللي الباك ده اتبنى منه مش متاح دلوقتي - اتوقف أو اتسحب أو صلاحيته خلصت. راجع حالته في الدليل، وبعدها ابني الباك تاني.";
    }

    /// <summary>The directory entry for a pack's source value, or null when the directory does not know that source.</summary>
    public static async Task<DirectoryEntry?> EntryForAsync(
        ISupplierDirectory? directory,
        string? source,
        CancellationToken cancellationToken)
    {
        if (directory is null || string.IsNullOrWhiteSpace(source))
        {
            return null;
        }

        var key = Key(source);
        return key is null
            ? null
            : await directory.FindBySourceAsync(key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The identity key of a stored source value. A pack records the handle or the address it was built from, not the kind,
    /// so the address parser is asked first: it refuses a handle, and the channel parser accepts an address and reads its
    /// first label as a handle - so asking the channel parser first would look up a channel called "https" for a pack built
    /// from a website. A value neither parser accepts is a source the directory cannot hold, and nothing is looked up.
    /// </summary>
    private static string? Key(string source)
    {
        var trimmed = source.Trim();
        if (trimmed.Length == 0 || trimmed.Any(char.IsWhiteSpace))
        {
            // A handle or an address has no spaces in it. Anything that does is not a source this directory could hold.
            return null;
        }

        if (SourceIdentity.TryWebsiteKey(trimmed, out var website, out _))
        {
            return website;
        }

        // The channel parser refuses some spellings the build accepts, and the canonical key function answers those with its
        // text normalisation - the same function a source is written with, so a recorded "@shop" finds the entry filed as
        // "telegram:shop" rather than missing it and letting the pack through unchecked.
        var channel = SourceIdentity.Key(SourceKind.TelegramChannel, trimmed);
        return channel.Length == 0 ? null : channel;
    }
}
