using SkiaSharp;

namespace SanfBox.Infrastructure.Documents;

internal static class PerceptualHasherForDocuments
{
    internal static (int Width, int Height) Size(byte[] image)
    {
        using var bitmap = SKBitmap.Decode(image);
        return bitmap is null ? (0, 0) : (bitmap.Width, bitmap.Height);
    }
}
