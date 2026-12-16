using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;

namespace SanfBox.Infrastructure.Importing;

/// <summary>
/// Reads the first table of a Word document as a table, because that is what a supplier's price list is. A document with
/// no table is refused with a sentence rather than read as prose: guessing which words in a paragraph are a price is how
/// an import invents data. A merged cell repeats the value it spans, so a category written once across three rows still
/// lands on all three.
/// </summary>
public sealed class DocxImportReader : IImportSheetReader
{
    public ImportSource Source => ImportSource.Docx;

    public Task<ImportSheet> ReadAsync(Stream content, string fileName, ImportLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);

        using var buffer = new MemoryStream();
        content.CopyTo(buffer);
        cancellationToken.ThrowIfCancellationRequested();

        if (buffer.Length > limits.MaxBytes)
        {
            return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile($"الملف أكبر من الحد المسموح ({limits.MaxBytes / (1024 * 1024)} ميجابايت).")));
        }

        buffer.Position = 0;

        try
        {
            using var document = WordprocessingDocument.Open(buffer, false);
            var main = document.MainDocumentPart;
            if (main?.Document?.Body is not { } body)
            {
                return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile("ملف الوورد مش مقروء.")));
            }

            if (main.VbaProjectPart is not null)
            {
                return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile("الملف ده فيه ماكرو جوّاه، وإحنا مش بنفتح ملفات فيها ماكرو.")));
            }

            var table = body.Elements<Table>().FirstOrDefault();
            if (table is null)
            {
                return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile("ملف الوورد مفيهوش جدول. حوّل الأسعار لجدول أو ابعتها XLSX.")));
            }

            var rows = new List<IReadOnlyList<string>>();
            foreach (var row in table.Elements<TableRow>())
            {
                if (rows.Count > limits.MaxRows)
                {
                    return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile($"الجدول فيه أكتر من {limits.MaxRows} صف.")));
                }

                var cells = new List<string>();
                foreach (var cell in row.Elements<TableCell>())
                {
                    var span = cell.TableCellProperties?.GridSpan?.Val?.Value ?? 1;
                    var text = string.Concat(cell.Descendants<Text>().Select(part => part.Text)).Trim();
                    if (text.Length > limits.MaxCellChars)
                    {
                        return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile($"فيه خلية أطول من {limits.MaxCellChars} حرف.")));
                    }

                    for (var index = 0; index < Math.Max(1, span); index++)
                    {
                        cells.Add(text);
                    }
                }

                if (cells.Count > limits.MaxColumns)
                {
                    return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile($"الجدول فيه أكتر من {limits.MaxColumns} عمود.")));
                }

                rows.Add(cells);
            }

            if (rows.Count == 0)
            {
                return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile("الجدول فاضي.")));
            }

            return Task.FromResult(new ImportSheet(Source, rows[0], rows.Skip(1).ToList(), []));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile("الملف مش مقروء كملف وورد، ممكن يكون تلف أو محمي بكلمة سر.")));
        }
    }
}
