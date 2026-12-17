using SanfBox.Application.Catalogue;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Building;

/// <summary>
/// Records what a build ended up with, so the next build of the same source does not pay for it again.
///
/// It lives here rather than in the host because the rules it applies are the product's, not the transport's: a product needs a
/// name to have an identity, the identity is supplier plus name - the value the offer store writes on every product row - and a
/// picture belongs to the product it was read for. The count it answers is how many pictures were kept, so a caller can say what
/// happened instead of hoping.
/// </summary>
public sealed class KeepProductPictures
{
    private readonly IProductPictures _pictures;
    private readonly ISupplierDirectory _directory;

    public KeepProductPictures(IProductPictures pictures, ISupplierDirectory directory)
    {
        _pictures = pictures;
        _directory = directory;
    }

    /// <summary>
    /// Keeps one picture per named product that carries a picture the build actually downloaded, and answers how many were kept.
    /// A source the directory does not know keeps nothing: without a supplier row there is no product row either, so a picture
    /// would have nothing to belong to.
    /// </summary>
    public async Task<int> RunAsync(
        string accountId,
        BuildPackResult built,
        string sourceIdentityKey,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentNullException.ThrowIfNull(built);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceIdentityKey);

        var supplier = await _directory.FindBySourceAsync(sourceIdentityKey, cancellationToken).ConfigureAwait(false);
        if (supplier is null)
        {
            return 0;
        }

        var kept = 0;
        foreach (var product in built.Document.Products)
        {
            if (string.IsNullOrWhiteSpace(product.Name) || product.ImageUrl is not { Length: > 0 } url)
            {
                continue;
            }

            if (!built.Pictures.TryGetValue(url, out var bytes) || bytes.Length == 0)
            {
                continue;
            }

            await _pictures.KeepAsync(
                    accountId,
                    ProductIdentity.For(supplier.SupplierId, product.Name),
                    url,
                    ContentTypeOf(url),
                    bytes,
                    product.PublishedAt,
                    cancellationToken)
                .ConfigureAwait(false);

            kept++;
        }

        return kept;
    }

    /// <summary>What these bytes are, from the address they came from. A picture's type is the source's, not a guess.</summary>
    public static string ContentTypeOf(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        var extension = Path.GetExtension(url.Split('?')[0]).ToLowerInvariant();
        return extension switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "application/octet-stream",
        };
    }
}
