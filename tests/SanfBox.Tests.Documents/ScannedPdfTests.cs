using System.Globalization;
using System.Text;
using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;
using SanfBox.Infrastructure.Images;
using SanfBox.Infrastructure.Importing;
using SkiaSharp;

namespace SanfBox.Tests.Documents;

/// <summary>
/// A scanned PDF read end to end: a page that is only a picture, no text layer at all, read by the worker's local OCR
/// and turned into lines. This is the path a supplier's photographed price list takes, and it is the one place where the
/// answer depends on a machine having tesseract, so it skips with a reason where it is not installed instead of failing.
/// </summary>
public sealed class ScannedPdfTests
{
    private static readonly ImportLimits Limits = ImportLimits.Default;

    [Fact]
    public async Task APdfThatIsOnlyAPictureIsReadByTheWorkerThroughOcr()
    {
        var readiness = await new OcrProbe(new ImageReaderOptions()).CheckAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(!readiness.Ready, "no usable tesseract here: " + (readiness.Detail ?? string.Join(", ", readiness.MissingLanguages)));

        var jpeg = Picture(["Product Name | Price", "Shampoo | 40", "Conditioner | 55"]);
        var pdf = PdfWithPicture(jpeg);

        // The picture itself is read first, so a failure below says whether the OCR or the PDF extraction is at fault.
        var scratch = Path.Combine(Path.GetTempPath(), "sanf-scan-" + Guid.NewGuid().ToString("N") + ".jpg");
        await File.WriteAllBytesAsync(scratch, jpeg, TestContext.Current.CancellationToken);
        try
        {
            var direct = await new TesseractOcr(new ImageReaderOptions()).ReadAsync(scratch, TestContext.Current.CancellationToken);
            Assert.True(direct.Count > 0, "tesseract read nothing from the rendered picture itself");
        }
        finally
        {
            File.Delete(scratch);
        }

        var worker = Path.Combine(AppContext.BaseDirectory, "SanfBox.Api.dll");
        Assert.True(File.Exists(worker), $"the worker assembly is not beside the tests: {worker}");

        var source = new PdfWorkerTextSource(new PdfWorkerOptions { WorkerAssemblyPath = worker, Timeout = TimeSpan.FromSeconds(90) });
        var text = await source.ReadAsync(new MemoryStream(pdf), Limits, TestContext.Current.CancellationToken);

        Assert.True(text.Refusal is null, $"{text.Refusal?.Code}: {text.Refusal?.Detail}");
        Assert.True(text.Scanned, "the page has no text layer, so it must be reported as a scan");
        Assert.NotEmpty(text.Lines);

        // The words have to be the words on the picture, not an empty read that happened to succeed.
        var joined = string.Join(" ", text.Lines);
        Assert.Contains("Shampoo", joined, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Renders the lines onto a white page and returns a JPEG of it.</summary>
    private static byte[] Picture(IReadOnlyList<string> lines)
    {
        using var bitmap = new SKBitmap(1000, 320);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var typeface = SKTypeface.FromFamilyName("Noto Sans") ?? SKTypeface.Default;
            using var font = new SKFont(typeface, 42);
            using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };

            var y = 70f;
            foreach (var line in lines)
            {
                canvas.DrawText(line, 40f, y, SKTextAlign.Left, font, paint);
                y += 80f;
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 92);
        return data.ToArray();
    }

    /// <summary>
    /// The smallest PDF that is one page showing one JPEG: catalog, pages, page, content stream and the image object,
    /// with the cross-reference table built from the real offsets so the file is valid rather than nearly valid.
    /// </summary>
    private static byte[] PdfWithPicture(byte[] jpeg)
    {
        var builder = new StringBuilder();
        var offsets = new List<int>();
        var output = new MemoryStream();

        void Write(string text)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            output.Write(bytes, 0, bytes.Length);
        }

        void Object(string body)
        {
            offsets.Add((int)output.Position);
            Write(body);
        }

        Write("%PDF-1.4\n");

        var content = "q 1000 0 0 320 0 436 cm /Im0 Do Q";
        Object("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");
        Object("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        Object("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 1000 800] /Resources << /XObject << /Im0 5 0 R >> >> /Contents 4 0 R >>\nendobj\n");
        Object($"4 0 obj\n<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n");

        offsets.Add((int)output.Position);
        Write("5 0 obj\n<< /Type /XObject /Subtype /Image /Width 1000 /Height 320 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + jpeg.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n");
        output.Write(jpeg, 0, jpeg.Length);
        Write("\nendstream\nendobj\n");

        var xref = (int)output.Position;
        Write("xref\n0 6\n");
        Write("0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            Write(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        }

        Write($"trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");

        _ = builder;
        return output.ToArray();
    }
}
