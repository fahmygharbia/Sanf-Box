using SanfBox.Application.Ports;
using SkiaSharp;

namespace SanfBox.Infrastructure.Images;

/// <summary>
/// One size for every picture in a pack: at most 900 pixels on the long side, always JPEG, so the
/// pack is small enough to hold a whole shop and every format a shop serves ends up the same.
/// </summary>
public sealed class SkiaPicturePreparer : IPicturePreparer
{
    private const int LongestSide = 900;
    private const int Quality = 82;

    public byte[] Prepare(byte[] original)
    {
        ArgumentNullException.ThrowIfNull(original);

        using var data = SKData.CreateCopy(original);
        using var bitmap = SKBitmap.Decode(data);
        if (bitmap is null || bitmap.Width == 0 || bitmap.Height == 0)
        {
            return original;
        }

        var scale = (double)LongestSide / Math.Max(bitmap.Width, bitmap.Height);
        using var sized = scale < 1
            ? bitmap.Resize(
                new SKImageInfo((int)Math.Round(bitmap.Width * scale), (int)Math.Round(bitmap.Height * scale), SKColorType.Rgba8888, SKAlphaType.Premul),
                new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear))
            : null;

        using var image = SKImage.FromBitmap(sized ?? bitmap);
        using var encoded = image.Encode(SKEncodedImageFormat.Jpeg, Quality);
        return encoded?.ToArray() ?? original;
    }
}
