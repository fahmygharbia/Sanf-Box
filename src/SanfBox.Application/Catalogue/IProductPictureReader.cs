namespace SanfBox.Application.Catalogue;

/// <summary>
/// One product's picture, as the account is allowed to see it: the bytes and what they are.
/// </summary>
public sealed record ProductPicture(Stream Content, string ContentType, string FileName);

/// <summary>
/// The picture one of the account's offers points at. The account comes first, so a picture belonging to someone else is not found
/// rather than refused - the answer must not say whether another account has that row.
///
/// It is a single picture at a time by design: the plan allows an individual download and not a bulk one, and a reader that can only
/// answer for one offer cannot be turned into a dump of every picture an account holds.
/// </summary>
public interface IProductPictureReader
{
    Task<ProductPicture?> ReadAsync(string accountId, string offerId, CancellationToken cancellationToken);
}
