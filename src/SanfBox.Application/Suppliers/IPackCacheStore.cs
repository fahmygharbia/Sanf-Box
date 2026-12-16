namespace SanfBox.Application.Suppliers;

/// <summary>
/// One supplier's built pack, kept so the next request for the same supplier does not pay for the pull
/// again. The signal is the cheap fact that says whether anything changed.
/// </summary>
public sealed record PackCacheEntry(
    string Id,
    SupplierKind Kind,
    string Value,
    string? Signal,
    int ProductCount,
    string SummaryJson,
    byte[] Docx,
    byte[] Pdf,
    DateTimeOffset BuiltAt,
    string? DocxPath = null,
    string? PdfPath = null);

/// <summary>One cached pack as the admin screen sees it: what it is, when, by which reader, and how big.</summary>
public sealed record PackCacheSummary(
    string Id,
    SupplierKind Kind,
    string Value,
    DateTimeOffset BuiltAt,
    int ProductCount,
    string? Reader,
    int DocxBytes,
    int PdfBytes);

/// <summary>Where built packs are cached, one row per supplier.</summary>
public interface IPackCacheStore
{
    Task<PackCacheEntry?> FindAsync(SupplierKind kind, string value, CancellationToken cancellationToken);

    /// <summary>Writes the entry for this supplier, replacing whatever was there and deleting it.</summary>
    Task SaveAsync(PackCacheEntry entry, CancellationToken cancellationToken);

    Task DeleteAsync(string id, CancellationToken cancellationToken);

    /// <summary>The cached files for one built pack, so a download does not die with the process.</summary>
    Task<(byte[] Docx, byte[] Pdf, string? Source, string? DocxPath, string? PdfPath, DateTimeOffset BuiltAt)?> FindByPackIdAsync(string packId, CancellationToken cancellationToken);

    /// <summary>Every cached pack, newest first, without its bytes.</summary>
    Task<IReadOnlyList<PackCacheSummary>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Empties the cache and answers how many entries went. The next build of any source is a real build.</summary>
    Task<int> ClearAsync(CancellationToken cancellationToken);
}
