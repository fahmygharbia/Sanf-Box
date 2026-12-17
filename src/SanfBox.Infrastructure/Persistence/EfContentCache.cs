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

    /// <summary>
    /// Test seam, and only that: awaited between finding no row and inserting, so a race test can hold two writers at the
    /// one point where the conflict is possible. Without it a test can only start two saves and hope they interleave.
    /// </summary>
    internal Func<CancellationToken, Task>? AfterUpdateWithoutRow { get; init; }

    /// <summary>How many inserts lost the race on the key and were turned into an update. Proves the conflict path ran.</summary>
    internal int Conflicts { get; private set; }

    public async Task<CachedEntry?> FindAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        await using var context = _contexts();

        var row = await context.ContentCache.AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToEntry(row);
    }

    /// <summary>
    /// One row per key, and the write is an upsert rather than a query followed by an insert. Two writers can reach the same
    /// key at the same moment - two passes that joined one read, or two processes - and a query-then-insert lets both see no
    /// row and then race on the key: the loser throws, and a reading that was actually fetched is lost. Updating first,
    /// inserting only when there is no row, and updating again when the insert lost the race, makes concurrent writers
    /// converge on one row whichever order they arrive in.
    /// </summary>
    public async Task SaveAsync(CachedEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Id);
        ArgumentException.ThrowIfNullOrWhiteSpace(entry.Account);

        if (await UpdateAsync(entry, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (AfterUpdateWithoutRow is not null)
        {
            await AfterUpdateWithoutRow(cancellationToken).ConfigureAwait(false);
        }

        await using var context = _contexts();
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

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Another writer inserted the same key between the update and this insert. Its row is the one that exists, so
            // this save becomes the update it would have been had the row been there.
            Conflicts++;
            context.ChangeTracker.Clear();

            if (!await UpdateAsync(entry, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }
        }
    }

    private async Task<bool> UpdateAsync(CachedEntry entry, CancellationToken cancellationToken)
    {
        await using var context = _contexts();

        var affected = await context.ContentCache
            .Where(cached => cached.Id == entry.Id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(cached => cached.Kind, entry.Kind.ToString())
                    .SetProperty(cached => cached.Source, entry.Source)
                    .SetProperty(cached => cached.Account, entry.Account)
                    .SetProperty(cached => cached.Payload, entry.Payload)
                    .SetProperty(cached => cached.ArtifactPath, entry.ArtifactPath)
                    .SetProperty(cached => cached.ByteSize, entry.ByteSize)
                    .SetProperty(cached => cached.Digest, entry.Digest)
                    .SetProperty(cached => cached.ObservedAt, entry.ObservedAt)
                    .SetProperty(cached => cached.StoredAt, entry.StoredAt),
                cancellationToken)
            .ConfigureAwait(false);

        return affected > 0;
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
