namespace SanfBox.Application.Catalogue;

/// <summary>
/// A product's picture, kept with the product. It is durable on purpose: the owner keeps pictures so a build does not pull the
/// same bytes again at full cost, and a picture that only lived in the cache would be lost the first time the cache was
/// cleared or an entry aged out. The cache is not in this path at all.
/// </summary>
public interface IProductPictures
{
    /// <summary>
    /// The bytes already kept for this address on this account, or null. This is what a build asks before it fetches: a hit
    /// means the picture has not changed and nothing leaves the machine.
    /// </summary>
    Task<byte[]?> StoredForUrlAsync(string accountId, string sourceUrl, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps this picture for this product identity, replacing whatever was kept. Answers true when the kept picture actually changed
    /// and false when the same address and the same bytes were already there, so a caller can tell "stored" from "unchanged".
    /// </summary>
    Task<bool> KeepAsync(
        string accountId,
        string identityKey,
        string sourceUrl,
        string contentType,
        byte[] content,
        DateTimeOffset observedAt,
        CancellationToken cancellationToken);

    /// <summary>The picture kept for this product identity, or null when none is kept or its bytes are gone.</summary>
    Task<ProductPicture?> ReadAsync(string accountId, string identityKey, CancellationToken cancellationToken);

    /// <summary>
    /// Removes the picture kept for a product and answers whether a row went. The bytes go with it only when no other picture
    /// row still points at them: the store is content-addressed, so two products can legitimately hold the same picture and
    /// deleting one must not take the other's bytes with it.
    /// </summary>
    Task<bool> DeleteAsync(string accountId, string identityKey, CancellationToken cancellationToken);
}
