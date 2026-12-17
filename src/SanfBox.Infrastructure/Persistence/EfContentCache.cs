using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Jobs;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The structured cache in the product's own database. The payload is text: a reading is structured facts, and keeping the
/// bytes of a picture in the same table as the facts about it would make every lookup read them.
/// </summary>
internal sealed class EfContentCache : IContentCache
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfContentCache(Func<SanfBoxDbContext> contexts)
    {
        _contexts = contexts;
    }

    public async Task<CachedEntry?> FindAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        await using var context = _contexts();

        var row = await context.ContentCache.AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToEntry(row);
    }

    public async Task SaveAsync(CachedEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Account);

        await using var context = _contexts();

        // One row per key: a second save of the same key replaces the reading rather than adding a second one beside it.
        var row = await context.ContentCache
            .FirstOrDefaultAsync(cached => cached.Id == entry.Id, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            context.ContentCache.Add(new ContentCacheRow
            {
                Id = entry.Id,
                Kind = entry.Kind.ToString(),
                Source = entry.Source,
                Account = entry.Account,
                Payload = entry.Payload,
                ArtifactPath = entry.ArtifactPath,
                ByteSize = entry.ByteSize,
                Digest = entry.Digest,
                ObservedAt = entry.ObservedAt,
                StoredAt = entry.StoredAt,
            });
        }
        else
        {
            row.Kind = entry.Kind.ToString();
            row.Source = entry.Source;
            row.Account = entry.Account;
            row.Payload = entry.Payload;
            row.ArtifactPath = entry.ArtifactPath;
            row.ByteSize = entry.ByteSize;
            row.Digest = entry.Digest;
            row.ObservedAt = entry.ObservedAt;
            row.StoredAt = entry.StoredAt;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        await using var context = _contexts();

        return await context.ContentCache
            .Where(entry => entry.ObservedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> DeleteForAccountAsync(string account, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(account);
        await using var context = _contexts();

        return await context.ContentCache
            .Where(entry => entry.Account == account)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> CountObservedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken)
    {
        await using var context = _contexts();

        // Observations only: a media file or an artifact written today is not a read of a source, and counting it would
        // spend the day's read ceiling on something that never read anything.
        return await context.ContentCache
            .CountAsync(entry => entry.ObservedAt >= since && entry.Kind == nameof(CacheKind.Observations), cancellationToken)
            .ConfigureAwait(false);
    }

    private static CachedEntry ToEntry(ContentCacheRow row) => new(
        row.Id,
        Enum.TryParse<CacheKind>(row.Kind, ignoreCase: false, out var kind) ? kind : CacheKind.Observations,
        row.Source,
        row.Account,
        row.Payload,
        row.ObservedAt,
        row.StoredAt,
        row.ArtifactPath,
        row.ByteSize,
        row.Digest);
}
