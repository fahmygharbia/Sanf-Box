using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;
using SanfBox.Infrastructure.Images;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace SanfBox.Infrastructure.Importing;

/// <summary>
/// Reads a PDF two ways. A file with a text layer is read as the lines it stores, and the header line decides the
/// columns. A file with no text layer is a scan: its page pictures are pulled out and read by the local OCR, which is
/// the same reader the rest of the program uses, so a scan never needs a paid service. A scan whose words cannot be
/// turned into a table is refused with a sentence asking for a spreadsheet rather than guessed into rows.
/// </summary>
public sealed class PdfImportReader : IImportSheetReader
{
    private readonly TesseractOcr? _ocr;

    public PdfImportReader(TesseractOcr? ocr = null) => _ocr = ocr;

    public ImportSource Source => ImportSource.Pdf;

    /// <summary>Below this much text on a page, the page is treated as a picture rather than as text.</summary>
    private const int TextLayerFloor = 24;

    public async Task<ImportSheet> ReadAsync(Stream content, string fileName, ImportLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        if (buffer.Length > limits.MaxBytes)
        {
            return ImportSheet.Refused(Source, ImportFault.RefusedFile($"الملف أكبر من الحد المسموح ({limits.MaxBytes / (1024 * 1024)} ميجابايت)."));
        }

        buffer.Position = 0;

        PdfDocument document;
        try
        {
            document = PdfDocument.Open(buffer);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return ImportSheet.Refused(Source, ImportFault.RefusedFile("الملف مش مقروء كـ PDF، ممكن يكون تلف أو محمي بكلمة سر."));
        }

        using (document)
        {
            var pages = Math.Min(document.NumberOfPages, limits.MaxPages);
            var lines = new List<string>();
            var scanPages = new List<int>();

            for (var number = 1; number <= pages; number++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = document.GetPage(number);
                var text = ContentOrderTextExtractor.GetText(page);
                if (text.Count(character => !char.IsWhiteSpace(character)) < TextLayerFloor)
                {
                    scanPages.Add(number);
                }

                lines.AddRange(text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0));
            }

            if (lines.Count == 0 && scanPages.Count == 0)
            {
                return ImportSheet.Refused(Source, ImportFault.RefusedFile("الملف مفيهوش صفحات مقروءة."));
            }

            if (lines.Count == 0)
            {
                // No text layer at all: this is a scan, and reading it needs the local OCR.
                if (_ocr is null)
                {
                    return ImportSheet.Refused(Source, ImportFault.RefusedFile("الملف سكان من غير نص، ومفيش قارئ صور متاح على الجهاز ده."));
                }

                lines.AddRange(await ReadScanAsync(document, scanPages, cancellationToken).ConfigureAwait(false));
                if (lines.Count == 0)
                {
                    return ImportSheet.Refused(Source, ImportFault.RefusedFile("مقدرناش نقرا كلام من الصفحات الممسوحة. ابعتها XLSX أو صورة أوضح."));
                }
            }

            var table = PdfTableLines.ToSheet(Source, lines, limits);
            return table;
        }
    }

    private async Task<IReadOnlyList<string>> ReadScanAsync(PdfDocument document, IReadOnlyList<int> pageNumbers, CancellationToken cancellationToken)
    {
        var lines = new List<string>();
        var folder = Path.Combine(Path.GetTempPath(), "sanfbox-import-" + Guid.NewGuid().ToString("N"));

        try
        {
            Directory.CreateDirectory(folder);
            var index = 0;
            foreach (var number in pageNumbers)
            {
                var page = document.GetPage(number);
                foreach (var image in page.GetImages())
                {
                    // PdfPig hands back a PNG for any embedded picture it can decode; a picture it cannot decode is
                    // skipped rather than guessed at.
                    byte[]? bytes = image.TryGetPng(out var png) ? png : null;
                    if (bytes is null)
                    {
                        continue;
                    }

                    var path = Path.Combine(folder, $"page-{number}-{index++}.png");
                    await File.WriteAllBytesAsync(path, bytes, cancellationToken).ConfigureAwait(false);

                    IReadOnlyList<OcrToken> tokens;
                    try
                    {
                        tokens = await _ocr!.ReadAsync(path, cancellationToken).ConfigureAwait(false);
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
                // A leftover temp folder is not worth failing an import over.
            }
        }

        return lines;
    }
}
