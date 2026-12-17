using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Importing;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// Reads a product's picture through the offer that points at it: the offer is resolved for the account first, then its product, then
/// the evidence row the picture was stored under, and finally the bytes through the import file store, which is itself account-scoped.
/// Every step narrows, so no step can be the one that forgets who is asking.
/// </summary>
public sealed class EfProductPictureReader : IProductPictureReader
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly IImportFileStore _files;
    private readonly IProductPictures? _pictures;

    public EfProductPictureReader(Func<SanfBoxDbContext> contexts, IImportFileStore files, IProductPictures? pictures = null)
    {
        _contexts = contexts;
        _files = files;
        _pictures = pictures;
    }

    public async Task<ProductPicture?> ReadAsync(string accountId, string offerId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(offerId);

        await using var context = _contexts();

        var offer = await context.Offers
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.Id == offerId && row.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        if (offer?.ProductId is not { Length: > 0 } productId)
        {
            return null;
        }

        var identity = await context.CatalogueProducts
            .AsNoTracking()
            .Where(product => product.Id == productId && product.AccountId == accountId)
            .Select(product => product.IdentityKey)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        // The picture kept with the product comes first: it is the durable one, kept so a build does not pull the same bytes
        // again. When none is kept - or its bytes are gone - the stored evidence row is tried, and only then is there no picture.
        if (_pictures is not null && identity is { Length: > 0 }
            && await _pictures.ReadAsync(accountId, identity, cancellationToken).ConfigureAwait(false) is { } kept)
        {
            return kept;
        }

        var picture = await context.FieldEvidence
            .AsNoTracking()
            .Where(row => row.AccountId == accountId && row.ProductId == productId && row.Field == "image")
            .OrderByDescending(row => row.ObservedAt)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (string.IsNullOrWhiteSpace(picture?.Value))
        {
            return null;
        }

        Stream content;
        try
        {
            content = await _files.OpenAsync(accountId, picture.Value, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException or IOException)
        {
            // The row points at bytes that are no longer there. That is a missing picture, not a broken request: the screen says
            // there is none rather than showing a server error.
            return null;
        }
        var extension = Path.GetExtension(picture.Value).ToLowerInvariant();
        var contentType = extension switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "application/octet-stream",
        };

        return new ProductPicture(content, contentType, "product-" + productId + extension);
    }
}
