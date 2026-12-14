using SkiaSharp;

namespace SanfBox.Infrastructure.Images;

/// <summary>A 64-bit difference hash: the same product photo reposted lands on the same bits.</summary>
public static class PerceptualHasher
{
    public static ulong? Compute(byte[] image)
    {
        ArgumentNullException.ThrowIfNull(image);

        using var bitmap = SKBitmap.Decode(image);
        if (bitmap is null)
        {
            return null;
        }

        using var small = new SKBitmap(9, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(small))
        {
            canvas.DrawBitmap(bitmap, new SKRect(0, 0, 9, 8), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
        }

        ulong hash = 0;
        var bit = 0;
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                var left = small.GetPixel(x, y);
                var right = small.GetPixel(x + 1, y);
                var leftLuma = (left.Red * 299) + (left.Green * 587) + (left.Blue * 114);
                var rightLuma = (right.Red * 299) + (right.Green * 587) + (right.Blue * 114);
                if (leftLuma > rightLuma)
                {
                    hash |= 1UL << bit;
                }

                bit++;
            }
        }

        return hash;
    }

    public static (int Width, int Height) Size(byte[] image)
    {
        using var bitmap = SKBitmap.Decode(image);
        return bitmap is null ? (0, 0) : (bitmap.Width, bitmap.Height);
    }
}
