using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;

namespace SanfBox.Infrastructure.Importing;

/// <summary>
/// Reads the first sheet of a workbook. Two things matter more than the reading itself. A cell that holds a formula and
/// no stored value is reported and left empty, because the only way to get a value out of it is to evaluate the formula
/// and a supplier's file is not something we execute. And a workbook that carries a macro part is refused even when its
/// name says xlsx, because the name is the uploader's claim and the part is the file's.
/// </summary>
public sealed class XlsxImportReader : IImportSheetReader
{
    public ImportSource Source => ImportSource.Xlsx;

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
            using var document = SpreadsheetDocument.Open(buffer, false);
            var workbookPart = document.WorkbookPart;
            if (workbookPart is null)
            {
                return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile("الملف مش مصنّف إكسل صالح.")));
            }

            if (workbookPart.VbaProjectPart is not null)
            {
                return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile("المصنّف ده فيه ماكرو جوّاه، وإحنا مش بنفتح ملفات فيها ماكرو.")));
            }

            var sheet = workbookPart.Workbook?.Sheets?.Elements<Sheet>().FirstOrDefault();
            if (sheet?.Id?.Value is not { } relationshipId || workbookPart.GetPartById(relationshipId) is not WorksheetPart worksheetPart)
            {
                return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile("المصنّف مفيهوش شيت فيه بيانات.")));
            }

            var shared = workbookPart.SharedStringTablePart?.SharedStringTable?.Elements<SharedStringItem>().Select(item => item.InnerText).ToList() ?? [];
            var faults = new List<ImportFault>();
            var rows = ReadRows(worksheetPart, shared, limits, faults);

            if (rows.Count == 0)
            {
                return Task.FromResult(new ImportSheet(Source, [], [], faults.Count > 0 ? faults : [ImportFault.RefusedFile("الشيت فاضي.")]));
            }

            return Task.FromResult(new ImportSheet(Source, rows[0], rows.Skip(1).ToList(), faults));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return Task.FromResult(ImportSheet.Refused(Source, ImportFault.RefusedFile("الملف مش مقروء كمصنّف إكسل، ممكن يكون تلف أو محمي بكلمة سر.")));
        }
    }

    private static List<IReadOnlyList<string>> ReadRows(
        WorksheetPart worksheetPart,
        IReadOnlyList<string> shared,
        ImportLimits limits,
        List<ImportFault> faults)
    {
        var rows = new List<IReadOnlyList<string>>();
        var sheetData = worksheetPart.Worksheet?.GetFirstChild<SheetData>();
        if (sheetData is null)
        {
            return rows;
        }

        foreach (var row in sheetData.Elements<Row>())
        {
            if (rows.Count > limits.MaxRows)
            {
                faults.Add(ImportFault.RefusedFile($"الشيت فيه أكتر من {limits.MaxRows} صف. قسّمه على ملفات أصغر."));
                return [];
            }

            var cells = new SortedDictionary<int, string>();
            foreach (var cell in row.Elements<Cell>())
            {
                var column = ColumnIndex(cell.CellReference?.Value);
                if (column > limits.MaxColumns)
                {
                    faults.Add(ImportFault.RefusedFile($"الصف {row.RowIndex?.Value} فيه أكتر من {limits.MaxColumns} عمود."));
                    return [];
                }

                if (cell.CellFormula is not null && string.IsNullOrEmpty(cell.CellValue?.Text))
                {
                    // Never evaluated: a formula's stored value is used when there is one, and its absence is reported.
                    faults.Add(ImportFault.FormulaWithoutValue(cell.CellReference?.Value ?? "?"));
                    cells[column] = string.Empty;
                    continue;
                }

                var value = Value(cell, shared);
                if (value.Length > limits.MaxCellChars)
                {
                    faults.Add(ImportFault.RefusedFile($"الخلية {cell.CellReference?.Value} أطول من {limits.MaxCellChars} حرف."));
                    return [];
                }

                cells[column] = value;
            }

            if (cells.Count == 0)
            {
                continue;
            }

            var width = cells.Keys.Max() + 1;
            var values = new string[width];
            for (var index = 0; index < width; index++)
            {
                values[index] = cells.TryGetValue(index, out var value) ? value : string.Empty;
            }

            rows.Add(values);
        }

        return rows;
    }

    private static string Value(Cell cell, IReadOnlyList<string> shared)
    {
        if (cell.DataType?.Value == CellValues.SharedString)
        {
            return int.TryParse(cell.CellValue?.Text, out var index) && index >= 0 && index < shared.Count ? shared[index] : string.Empty;
        }

        if (cell.DataType?.Value == CellValues.InlineString)
        {
            return cell.InlineString?.InnerText ?? string.Empty;
        }

        return cell.CellValue?.Text ?? string.Empty;
    }

    /// <summary>The zero-based column of a cell reference such as C12. A missing reference means the first column.</summary>
    public static int ColumnIndex(string? reference)
    {
        if (string.IsNullOrEmpty(reference))
        {
            return 0;
        }

        var column = 0;
        foreach (var character in reference)
        {
            if (character is >= 'A' and <= 'Z')
            {
                column = (column * 26) + (character - 'A' + 1);
            }
            else if (character is >= 'a' and <= 'z')
            {
                column = (column * 26) + (character - 'a' + 1);
            }
            else
            {
                break;
            }
        }

        return column == 0 ? 0 : column - 1;
    }
}
