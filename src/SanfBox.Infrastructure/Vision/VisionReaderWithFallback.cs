using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Vision;

/// <summary>
/// The reader the tool actually uses: the primary first, the fallback only when the primary is out of
/// free quota or cannot answer. The reading says which model served it, so nothing downstream has to
/// guess where a row came from.
/// </summary>
public sealed class VisionReaderWithFallback : IProductVisionReader
{
    private readonly IProductVisionReader _primary;
    private readonly IProductVisionReader _fallback;

    public VisionReaderWithFallback(IProductVisionReader primary, IProductVisionReader fallback)
    {
        _primary = primary;
        _fallback = fallback;
    }

    public string Name => _primary.Name + " with " + _fallback.Name;

    public async Task<VisionReading> ReadAsync(
        IReadOnlyList<VisionImage> images,
        string? postText,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(images);

        var primary = await _primary.ReadAsync(images, postText, cancellationToken).ConfigureAwait(false);
        if (!primary.QuotaExhausted && primary.Failure is null)
        {
            return primary;
        }

        var fallback = await _fallback.ReadAsync(images, postText, cancellationToken).ConfigureAwait(false);
        if (fallback.Failure is null)
        {
            return fallback;
        }

        return VisionReading.Failed(
            Name,
            "primary: " + (primary.Failure ?? "answered") + "; fallback: " + fallback.Failure,
            primary.QuotaExhausted && fallback.QuotaExhausted);
    }
}
