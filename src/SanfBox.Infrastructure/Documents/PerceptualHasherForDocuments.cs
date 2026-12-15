using SkiaSharp;

namespace SanfBox.Infrastructure.Documents;

internal static class PerceptualHasherForDocuments
{
    internal static (int Width, int Height) Size(byte[] image)
    {
        ArgumentNullException.ThrowIfNull(image);

        // SKBitmap.Decode throws on bytes that are not a picture (an HTML error page saved by a photo
        // link, a truncated download), so a miss is caught here instead of failing the whole file.
        try
        {
            using var bitmap = SKBitmap.Decode(image);
            return bitmap is null ? (0, 0) : (bitmap.Width, bitmap.Height);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or TypeInitializationException or DllNotFoundException)
        {
            return (0, 0);
        }
    }
}
