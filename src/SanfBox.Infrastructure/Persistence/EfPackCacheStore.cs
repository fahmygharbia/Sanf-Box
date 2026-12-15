using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>The pack cache on top of the tool's own database: one row per supplier, replaced in place.</summary>
public sealed class EfPackCacheStore : IPackCacheStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;

    public EfPackCacheStore(Func<SanfBoxDbContext> contexts, TimeProvider clock)
    {
        _contexts = contexts;
        _clock = clock;
    }

    public async Task<PackCacheEntry?> FindAsync(SupplierKind kind, string value, CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var row = await context.PackCache
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Kind == kind && entry.Value == value, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToRecord(row);
    }

    public async Task SaveAsync(PackCacheEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        await using var context = _contexts();
        var row = await context.PackCache
            .FirstOrDefaultAsync(cached => cached.Kind == entry.Kind && cached.Value == entry.Value, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new PackCache
            {
                Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                Kind = entry.Kind,
                Value = entry.Value,
                SummaryJson = entry.SummaryJson,
                Docx = entry.Docx,
                Pdf = entry.Pdf,
            };
            context.PackCache.Add(row);
        }

        // The replaced row is overwritten rather than kept: one supplier, one cached pack.
        row.Signal = entry.Signal;
        row.ProductCount = entry.ProductCount;
        row.SummaryJson = entry.SummaryJson;
        row.Docx = entry.Docx;
        row.Pdf = entry.Pdf;
        row.BuiltAt = _clock.GetUtcNow();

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

        context.PackCache.Remove(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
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
                cached.Kind,
                cached.Value,
                cached.BuiltAt,
                cached.ProductCount,
                cached.SummaryJson,
                DocxBytes = cached.Docx.Length,
                PdfBytes = cached.Pdf.Length,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. rows.Select(row => new PackCacheSummary(
                row.Id,
                row.Kind,
                row.Value,
                row.BuiltAt,
                row.ProductCount,
                ReaderOf(row.SummaryJson),
                row.DocxBytes,
                row.PdfBytes)),
        ];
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
        new(row.Id, row.Kind, row.Value, row.Signal, row.ProductCount, row.SummaryJson, row.Docx, row.Pdf, row.BuiltAt);
}
