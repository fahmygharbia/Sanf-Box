using System.Globalization;
using System.Text;
using System.Text.Json;
using SanfBox.Infrastructure.Images;
using SanfBox.Infrastructure.Importing;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace SanfBox.Api;

/// <summary>
/// The PDF parser, reachable only as a child process. The API re-invokes its own executable with one argument and this
/// runs instead of the web host, which is why an untrusted PDF is never parsed in the process that serves requests:
/// this code has a heap ceiling and a wall clock over it, and the parent kills it when either trips. A file that kills
/// this process becomes a refused upload with a sentence.
///
/// PdfPig 0.1.16 is used knowingly. Two published high-severity advisories describe uncontrolled recursion in it
/// (GHSA-5h2j-f7p2-ffcx / CVE-2026-150677 on optional-content structures, GHSA-p7c2-wpq6-7vh2 / CVE-2026-135173 on
/// AcroForm /Kids). Both list no patched version; each references a fix commit and only prerelease 0.1.17 builds exist,
/// which nobody here has checked for that commit. What the containment above guarantees is therefore narrow and true:
/// the API process survives and the file is refused. evidence/SP-005-import.md records this.
/// </summary>
public static class PdfWorker
{
    public const string Flag = "--pdf-worker";

    /// <summary>True when this process was started to read one PDF rather than to serve.</summary>
    public static bool IsInvocation(string[] args) => args.Length >= 2 && args[0] == Flag;

    public static int Run(string[] args)
    {
        var path = args[1];
        var pages = args.Length >= 3 && int.TryParse(args[2], CultureInfo.InvariantCulture, out var limit) ? limit : 60;

        string json;
        try
        {
            json = Read(path, pages);
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            json = Refused("refused-file", "الملف مش مقروء كـ PDF، ممكن يكون تلف أو محمي بكلمة سر. حوّله XLSX.");
            _ = exception;
        }

        Console.Out.Write(json);
        Console.Out.Flush();
        return 0;
    }

    private static string Read(string path, int pageLimit)
    {
        using var stream = File.OpenRead(path);
        using var document = PdfDocument.Open(stream);

        var lines = new List<string>();
        var scannedPages = new List<int>();
        var count = Math.Min(document.NumberOfPages, pageLimit);

        for (var number = 1; number <= count; number++)
        {
            var page = document.GetPage(number);
            var text = ContentOrderTextExtractor.GetText(page);
            if (text.Count(character => !char.IsWhiteSpace(character)) < 24)
            {
                scannedPages.Add(number);
            }

            lines.AddRange(text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0));
        }

        if (lines.Count == 0 && scannedPages.Count == 0)
        {
            return Refused("refused-file", "الملف مفيهوش صفحات مقروءة.");
        }

        var scanned = false;
        if (lines.Count == 0)
        {
            scanned = true;
            lines.AddRange(ReadScans(document, scannedPages));
            if (lines.Count == 0)
            {
                return Refused("refused-file", "مقدرناش نقرا كلام من الصفحات الممسوحة. ابعتها XLSX أو صورة أوضح.");
            }
        }

        return Json(new { lines, scanned, refusal = (object?)null });
    }

    /// <summary>The page pictures of a scan, read by the local tesseract. No paid service is involved.</summary>
    private static IReadOnlyList<string> ReadScans(PdfDocument document, IReadOnlyList<int> pageNumbers)
    {
        var ocr = new TesseractOcr(new ImageReaderOptions());
        var folder = Path.Combine(Path.GetTempPath(), "sanfbox-pdf-ocr-" + Guid.NewGuid().ToString("N"));
        var lines = new List<string>();

        try
        {
            Directory.CreateDirectory(folder);
            var index = 0;
            foreach (var number in pageNumbers)
            {
                var page = document.GetPage(number);
                foreach (var image in page.GetImages())
                {
                    // A PNG the decoder can produce is used as it is; a JPEG the PDF embeds (which is what a scan
                    // usually is) is written out unchanged, because re-encoding it would only lose detail the OCR needs.
                    string file;
                    if (image.TryGetPng(out var png))
                    {
                        file = Path.Combine(folder, $"page-{number}-{index++}.png");
                        File.WriteAllBytes(file, png);
                    }
                    else if (image.RawBytes is { Length: > 3 } raw
                        && raw[0] == 0xFF && raw[1] == 0xD8 && raw[2] == 0xFF)
                    {
                        file = Path.Combine(folder, $"page-{number}-{index++}.jpg");
                        File.WriteAllBytes(file, raw.ToArray());
                    }
                    else
                    {
                        continue;
                    }

                    IReadOnlyList<OcrToken> tokens;
                    try
                    {
                        tokens = ocr.ReadAsync(file, CancellationToken.None).GetAwaiter().GetResult();
                    }
                    catch (OcrUnavailableException)
                    {
                        return [];
                    }

                    lines.AddRange(ScanLines.From(tokens));
                }
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, recursive: true);
                }
            }
            catch (IOException)
            {
                // Leftover temp files are not worth failing the read.
            }
        }

        return lines;
    }

    private static string Refused(string code, string detail) => Json(new { lines = Array.Empty<string>(), scanned = false, refusal = new { code, detail } });

    private static string Json(object value) => JsonSerializer.Serialize(value);
}
