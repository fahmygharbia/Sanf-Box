using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>The pack cache on top of the tool's own database: one row per supplier, replaced in place.</summary>
public sealed class EfPackCacheStore : IPackCacheStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;
    private readonly SanfBox.Infrastructure.Storage.PackFileStore _files;

    public EfPackCacheStore(
        Func<SanfBoxDbContext> contexts,
        TimeProvider clock,
        SanfBox.Infrastructure.Storage.PackFileStore files)
    {
        _contexts = contexts;
        _clock = clock;
        _files = files;
    }

    public async Task<PackCacheEntry?> FindAsync(SupplierKind kind, string value, string? accountId, CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var row = await context.PackCache
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Kind == kind && entry.Value == value && entry.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToRecord(row);
    }

    public async Task SaveAsync(PackCacheEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        await using var context = _contexts();
        var row = await context.PackCache
            .FirstOrDefaultAsync(cached => cached.Kind == entry.Kind && cached.Value == entry.Value && cached.AccountId == entry.AccountId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new PackCache
            {
                Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                Kind = entry.Kind,
                Value = entry.Value,
                AccountId = entry.AccountId,
                SummaryJson = entry.SummaryJson,
                Docx = [],
                Pdf = [],
                DocxPath = entry.DocxPath,
                XlsxPath = entry.XlsxPath,
                PdfPath = entry.PdfPath,
                PackId = entry.Id,
            };
            context.PackCache.Add(row);
        }

        // The replaced row is overwritten rather than kept: one supplier, one cached pack.
        row.Signal = entry.Signal;
        row.ProductCount = entry.ProductCount;
        row.ImageCount = entry.ImageCount;
        row.SummaryJson = entry.SummaryJson;

        // The bytes are on disk; the row carries the paths. A row that claims files it does not have is the
        // bug that made a download say "expired" for a pack the cache was holding.
        row.DocxPath = entry.DocxPath;
        row.XlsxPath = entry.XlsxPath;
        row.PdfPath = entry.PdfPath;
        row.Docx = [];
        row.Pdf = [];
        row.BuiltAt = _clock.GetUtcNow();
        row.PackId = entry.Id;
        row.AccountId = entry.AccountId;

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.PackCache.FirstOrDefaultAsync(cached => cached.Id == id, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return;
        }

        _files.Delete(row.DocxPath);
        _files.Delete(row.XlsxPath);
        _files.Delete(row.PdfPath);
        context.PackCache.Remove(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<(byte[] Docx, byte[] Pdf, string? Source, string? DocxPath, string? PdfPath, string? XlsxPath, DateTimeOffset BuiltAt, string? AccountId)?> FindByPackIdAsync(string packId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packId);

        await using var context = _contexts();
        var row = await context.PackCache
            .AsNoTracking()
            .FirstOrDefaultAsync(cached => cached.PackId == packId, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : (row.Docx, row.Pdf, row.Value, row.DocxPath, row.PdfPath, row.XlsxPath, row.BuiltAt, row.AccountId);
    }

    public async Task<(string? Source, string? AccountId)?> PackIdentityAsync(string packId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packId);

        await using var context = _contexts();
        var row = await context.PackCache
            .AsNoTracking()
            .Where(cached => cached.PackId == packId)
            .Select(cached => new { cached.Value, cached.AccountId })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : (row.Value, row.AccountId);
    }

    public async Task<IReadOnlyList<PackCacheSummary>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var rows = await context.PackCache
            .AsNoTracking()
            .OrderByDescending(cached => cached.BuiltAt)
            .Select(cached => new
            {
                cached.Id,
                cached.PackId,
                cached.Kind,
                cached.Value,
                cached.BuiltAt,
                cached.ProductCount,
                cached.ImageCount,
                cached.SummaryJson,
                cached.AccountId,
                DocxBytes = cached.Docx.Length,
                PdfBytes = cached.Pdf.Length,
                DocxPath = cached.DocxPath,
                XlsxPath = cached.XlsxPath,
                PdfPath = cached.PdfPath,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. rows.Select(row => new PackCacheSummary(
                // The id this list hands out has to be the id the download routes accept, and those resolve a cached pack by its pack id
                // rather than by the cache row's own key. The two were different: a build announced one id, this list printed another, and a
                // screen that took an id from the list and asked for that pack's file was answered 404 once the in-memory copy was gone.
                // The pack id is the one the build announced, so it is the one everything hands out; a row written before the column
                // existed has none and falls back to its own key.
                string.IsNullOrEmpty(row.PackId) ? row.Id : row.PackId,
                row.Kind,
                row.Value,
                row.BuiltAt,
                row.ProductCount,
                row.ImageCount,
                ReaderOf(row.SummaryJson),
                // The stored blob is empty on a real build - the bytes live on disk and the row keeps the path - so a size taken from the
                // blob alone reads zero for every pack the product actually built. The file's own length is the truth when there is one.
                SizeOf(row.DocxBytes, row.DocxPath),
                SizeOf(row.PdfBytes, row.PdfPath),
                row.SummaryJson,
                row.AccountId)),
        ];
    }

    /// <summary>A cached file's size: the file's own length when the path is still there, the stored blob's length otherwise.</summary>
    private static int SizeOf(int storedBytes, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return storedBytes;
        }

        var file = new FileInfo(path);
        return file.Exists ? (int)Math.Min(file.Length, int.MaxValue) : storedBytes;
    }

    public async Task<int> ClearAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var rows = await context.PackCache.ToListAsync(cancellationToken).ConfigureAwait(false);
        if (rows.Count == 0)
        {
            return 0;
        }

        context.PackCache.RemoveRange(rows);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count;
    }

    /// <summary>Which reader produced the cached pack, read from the summary that was stored with it.</summary>
    private static string? ReaderOf(string summaryJson)
    {
        try
        {
            return System.Text.Json.Nodes.JsonNode.Parse(summaryJson)?["reader"]?.GetValue<string>();
        }
        catch (System.Text.Json.JsonException)
        {
            // A summary stored by an older build has no reader: saying nothing beats failing the list.
            return null;
        }
    }

    private static PackCacheEntry ToRecord(PackCache row) =>
        new(row.Id, row.AccountId, row.Kind, row.Value, row.Signal, row.ProductCount, row.ImageCount, row.SummaryJson, row.Docx, row.Pdf, row.BuiltAt, row.DocxPath, row.PdfPath, row.XlsxPath);
}
