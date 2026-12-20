namespace SanfBox.Application.Suppliers;

/// <summary>
/// One supplier's built pack, kept so the next request for the same supplier does not pay for the pull
/// again. The signal is the cheap fact that says whether anything changed.
/// </summary>
public sealed record PackCacheEntry(
    string Id,
    string? AccountId,
    SupplierKind Kind,
    string Value,
    string? Signal,
    int ProductCount,

    /// <summary>
    /// How many pictures this pack carries. Required rather than defaulted, because a write that forgot it would record nothing and the
    /// image ceiling would then wave an oversize export through. Nullable on purpose: null means nobody recorded it (a row written before
    /// the column existed), and zero means the build genuinely produced no pictures - two different facts, and the ceiling refuses the first
    /// while allowing the second.
    /// </summary>
    int? ImageCount,
    string SummaryJson,
    byte[] Docx,
    byte[] Pdf,
    DateTimeOffset BuiltAt,
    string? DocxPath = null,
    string? PdfPath = null,
    string? XlsxPath = null);

/// <summary>One cached pack as the admin screen sees it: what it is, when, by which reader, and how big.</summary>
public sealed record PackCacheSummary(
    string Id,
    SupplierKind Kind,
    string Value,
    DateTimeOffset BuiltAt,
    int ProductCount,
    int? ImageCount,
    string? Reader,
    int DocxBytes,
    int PdfBytes,
    string? SummaryJson = null,
    string? AccountId = null);

/// <summary>
/// The one rule for reading the cache's list: a build belongs to the account that built it, and a list is a read, so it must not
/// cross accounts. The summary used to carry no account at all, which made every list route over it a cross-account read - the same
/// fault as a write that moves another account's row, on the other side of the same boundary.
/// </summary>
public static class PackCacheList
{
    /// <summary>
    /// Only the builds this account made. A summary with no account is not anybody's and is never returned: a row written before the
    /// account was carried cannot be attributed, and guessing an owner is how a leak gets shipped.
    /// </summary>
    public static IReadOnlyList<PackCacheSummary> ForAccount(IEnumerable<PackCacheSummary> summaries, string accountId)
    {
        ArgumentNullException.ThrowIfNull(summaries);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        return summaries
            .Where(summary => summary.AccountId is { Length: > 0 } owner && string.Equals(owner, accountId, StringComparison.Ordinal))
            .ToList();
    }
}

/// <summary>Where built packs are cached, one row per supplier.</summary>
public interface IPackCacheStore
{
    /// <summary>
    /// The cached pack for this account's build of that supplier. The account is part of the key: one supplier's
    /// cached pack belongs to the account that built it, and another account building the same supplier gets its own
    /// rather than replacing somebody else's.
    /// </summary>
    Task<PackCacheEntry?> FindAsync(SupplierKind kind, string value, string? accountId, CancellationToken cancellationToken);

    /// <summary>Writes the entry for this supplier, replacing whatever was there and deleting it.</summary>
    Task SaveAsync(PackCacheEntry entry, CancellationToken cancellationToken);

    Task DeleteAsync(string id, CancellationToken cancellationToken);

    /// <summary>
    /// The cached files for one built pack, so a download does not die with the process. The account that built it
    /// comes back too: a cached pack is one person's document and the download has to check who is asking.
    /// </summary>
    Task<(byte[] Docx, byte[] Pdf, string? Source, string? DocxPath, string? PdfPath, string? XlsxPath, DateTimeOffset BuiltAt, string? AccountId)?> FindByPackIdAsync(string packId, CancellationToken cancellationToken);

    /// <summary>
    /// The owner and the source of one cached pack, without its bytes. A download asks this before it hands a file over:
    /// the bytes are the expensive part, and the question is only whether the source may still be read.
    /// </summary>
    Task<(string? Source, string? AccountId)?> PackIdentityAsync(string packId, CancellationToken cancellationToken);

    /// <summary>Every cached pack, newest first, without its bytes.</summary>
    Task<IReadOnlyList<PackCacheSummary>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Empties the cache and answers how many entries went. The next build of any source is a real build.</summary>
    Task<int> ClearAsync(CancellationToken cancellationToken);
}
