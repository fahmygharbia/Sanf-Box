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
    DateTimeOffset BuiltAt);

/// <summary>Where built packs are cached, one row per supplier.</summary>
public interface IPackCacheStore
{
    Task<PackCacheEntry?> FindAsync(SupplierKind kind, string value, CancellationToken cancellationToken);

    /// <summary>Writes the entry for this supplier, replacing whatever was there and deleting it.</summary>
    Task SaveAsync(PackCacheEntry entry, CancellationToken cancellationToken);

    Task DeleteAsync(string id, CancellationToken cancellationToken);
}
