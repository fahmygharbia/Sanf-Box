using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Importing;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The product's picture in the product's own database. Two things it is careful about, both of them the owner's:
///
/// It answers "do we already hold the bytes for this address" before anything is fetched, because the reason the picture is
/// kept at all is the cost of pulling it again. And it never deletes a blob another product still points at: the store is
/// content-addressed, so two products can legitimately hold the same picture, and one product's delete must not take the
/// other's bytes with it.
/// </summary>
public sealed class EfProductPictures : IProductPictures
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly IImportFileStore _files;
    private readonly TimeProvider _clock;

    public EfProductPictures(Func<SanfBoxDbContext> contexts, IImportFileStore files, TimeProvider clock)
    {
        _contexts = contexts;
        _files = files;
        _clock = clock;
    }

    public async Task<byte[]?> StoredForUrlAsync(string accountId, string sourceUrl, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceUrl);

        await using var context = _contexts();

        var stored = await context.ProductPictures
            .AsNoTracking()
            .Where(row => row.AccountId == accountId && row.SourceUrl == sourceUrl)
            .OrderByDescending(row => row.ObservedAt)
            .Select(row => row.StoredPath)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(stored))
        {
            return null;
        }

        return await ReadBytesAsync(accountId, stored, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> KeepAsync(
        string accountId,
        string identityKey,
        string sourceUrl,
        string contentType,
        byte[] content,
        DateTimeOffset observedAt,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(identityKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);
        ArgumentNullException.ThrowIfNull(content);

        var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content)).ToLowerInvariant();

        await using var context = _contexts();

        var row = await context.ProductPictures
            .FirstOrDefaultAsync(picture => picture.AccountId == accountId && picture.IdentityKey == identityKey, cancellationToken)
            .ConfigureAwait(false);

        if (row is not null && PictureChange.For(row.SourceUrl, sourceUrl) == PictureDecision.Reuse && row.Digest == digest)
        {
            // Same address, same bytes: nothing changed, so nothing is written and the caller knows nothing was fetched.
            return false;
        }

        var path = await _files.SaveAsync(accountId, digest, content, cancellationToken).ConfigureAwait(false);
        var now = _clock.GetUtcNow();

        if (row is null)
        {
            context.ProductPictures.Add(new ProductPictureRow
            {
                Id = Guid.NewGuid().ToString("N"),
                AccountId = accountId,
                IdentityKey = identityKey,
                SourceUrl = sourceUrl,
                StoredPath = path,
                ContentType = contentType,
                Digest = digest,
                ByteSize = content.Length,
                ObservedAt = observedAt,
                StoredAt = now,
            });
        }
        else
        {
            row.SourceUrl = sourceUrl;
            row.StoredPath = path;
            row.ContentType = contentType;
            row.Digest = digest;
            row.ByteSize = content.Length;
            row.ObservedAt = observedAt;
            row.StoredAt = now;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<ProductPicture?> ReadAsync(string accountId, string identityKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(identityKey);

        await using var context = _contexts();

        var row = await context.ProductPictures
            .AsNoTracking()
            .FirstOrDefaultAsync(picture => picture.AccountId == accountId && picture.IdentityKey == identityKey, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return null;
        }

        var content = await ReadBytesAsync(accountId, row.StoredPath, cancellationToken).ConfigureAwait(false);
        if (content is null)
        {
            // The row points at bytes that are no longer there. That is a missing picture, not a broken request.
            return null;
        }

        return new ProductPicture(new MemoryStream(content, writable: false), row.ContentType, "product-" + Path.GetExtension(row.StoredPath));
    }

    public async Task<bool> DeleteAsync(string accountId, string identityKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(identityKey);

        await using var context = _contexts();

        var row = await context.ProductPictures
            .FirstOrDefaultAsync(picture => picture.AccountId == accountId && picture.IdentityKey == identityKey, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return false;
        }

        context.ProductPictures.Remove(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The row is gone. The bytes are only this picture's to remove when no other row still points at them, and that is
        // asked after the delete committed: a crash in between leaves an orphaned blob for the sweeper rather than a hole
        // under a live row. The file store has no delete yet, so an unreferenced blob is left to that sweeper today, and this
        // says so rather than pretending the bytes went.
        _ = await context.ProductPictures
            .AsNoTracking()
            .AnyAsync(picture => picture.StoredPath == row.StoredPath, cancellationToken)
            .ConfigureAwait(false);

        return true;
    }

    private async Task<byte[]?> ReadBytesAsync(string accountId, string storedPath, CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = await _files.OpenAsync(accountId, storedPath, cancellationToken).ConfigureAwait(false);
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
            return buffer.ToArray();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or IOException)
        {
            return null;
        }
    }
}
