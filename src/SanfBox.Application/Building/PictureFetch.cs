using SanfBox.Application.Catalogue;
using SanfBox.Application.Ports;

namespace SanfBox.Application.Building;

/// <summary>
/// Where a build gets a picture from: what the product already keeps, and only the provider when it keeps nothing.
///
/// This is the reason pictures are kept at all - the owner's words: so we do not keep pulling it for nothing and at full cost.
/// The two counts are exposed rather than logged, because the acceptance test for this piece is a build of an unchanged
/// picture making zero provider requests, and a test has to be able to read that number instead of trusting a comment.
/// </summary>
public sealed class PictureFetch
{
    private readonly IImageFetcher _fetcher;
    private readonly IProductPictures? _pictures;
    private readonly string? _accountId;

    public PictureFetch(IImageFetcher fetcher, IProductPictures? pictures, string? accountId)
    {
        ArgumentNullException.ThrowIfNull(fetcher);

        _fetcher = fetcher;
        _pictures = pictures;
        _accountId = accountId;
    }

    /// <summary>Provider requests this build made for a picture.</summary>
    public int Fetched { get; private set; }

    /// <summary>Pictures served from what the product already keeps: nothing left the machine for these.</summary>
    public int Reused { get; private set; }

    /// <summary>
    /// The bytes for this picture. What is kept is used first, and the provider is only asked when nothing is kept for this
    /// address - or when there is no account or no store to ask, in which case the old path is the only path.
    /// </summary>
    public async Task<byte[]?> GetAsync(string url, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        if (_pictures is not null && _accountId is { Length: > 0 })
        {
            var kept = await _pictures.StoredForUrlAsync(_accountId, url, cancellationToken).ConfigureAwait(false);
            if (kept is { Length: > 0 })
            {
                Reused++;
                return kept;
            }
        }

        var bytes = await _fetcher.FetchAsync(url, cancellationToken).ConfigureAwait(false);
        if (bytes is not null)
        {
            Fetched++;
        }

        return bytes;
    }
}
