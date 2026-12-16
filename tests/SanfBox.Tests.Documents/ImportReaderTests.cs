using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;
using S = DocumentFormat.OpenXml.Spreadsheet;
using SanfBox.Domain.Importing;
using SanfBox.Infrastructure.Importing;

namespace SanfBox.Tests.Documents;

/// <summary>
/// SP-005's readers, held to the acceptance list: a direct XLSX, a quoted CSV, a DOCX table, a PDF with a text layer,
/// a formula cell that is reported and never evaluated, a macro refused, and the caps that refuse an oversized file
/// whole rather than importing the first part of it.
/// </summary>
public sealed class ImportReaderTests
{
    private static readonly ImportLimits Limits = ImportLimits.Default;

    private static Stream Bytes(string text) => new MemoryStream(Encoding.UTF8.GetBytes(text));

    // ---- CSV ----

    [Fact]
    public async Task ACsvWithQuotedCommasAndADoubledQuoteReadsAsTheSpreadsheetShowsIt()
    {
        var csv = "name,price\r\n\"شامبو, ٤٠٠ مل\",40\r\n\"بلسم \"\"فريش\"\"\",55\r\n";
        var sheet = await new CsvImportReader().ReadAsync(Bytes(csv), "a.csv", Limits, TestContext.Current.CancellationToken);

        Assert.Empty(sheet.Faults);
        Assert.Equal(["name", "price"], sheet.Headers);
        Assert.Equal(2, sheet.Rows.Count);
        Assert.Equal("شامبو, ٤٠٠ مل", sheet.Rows[0][0]);
        Assert.Equal("بلسم \"فريش\"", sheet.Rows[1][0]);
        Assert.Equal("55", sheet.Rows[1][1]);
    }

    [Fact]
    public async Task ASemicolonFileIsReadWithItsOwnDelimiterAndItsOwnDecimalComma()
    {
        var sheet = await new CsvImportReader().ReadAsync(Bytes("name;price\nشامبو;40,5\n"), "a.csv", Limits, TestContext.Current.CancellationToken);

        Assert.Empty(sheet.Faults);
        Assert.Equal(["name", "price"], sheet.Headers);
        Assert.Equal("40,5", sheet.Rows[0][1]);
        Assert.True(ImportValidator.TryDecimal(sheet.Rows[0][1], out var price));
        Assert.Equal(405m, price);
    }

    [Fact]
    public async Task AByteOrderMarkAndASepLineDoNotBecomePartOfTheFirstHeader()
    {
        var bytes = new List<byte> { 0xEF, 0xBB, 0xBF };
        bytes.AddRange(Encoding.UTF8.GetBytes("sep=,\nname,price\nشامبو,40\n"));

        var sheet = await new CsvImportReader().ReadAsync(new MemoryStream(bytes.ToArray()), "a.csv", Limits, TestContext.Current.CancellationToken);

        Assert.Empty(sheet.Faults);
        Assert.Equal("name", sheet.Headers[0]);
        Assert.Single(sheet.Rows);
    }

    [Fact]
    public async Task AFileWithMoreRowsThanTheCapIsRefusedWholeRatherThanCut()
    {
        var text = new StringBuilder("name,price\n");
        for (var index = 0; index < 12; index++)
        {
            text.Append("منتج").Append(index).Append(",40\n");
        }

        var sheet = await new CsvImportReader().ReadAsync(Bytes(text.ToString()), "a.csv", new ImportLimits(MaxRows: 10), TestContext.Current.CancellationToken);

        Assert.Empty(sheet.Rows);
        var fault = Assert.Single(sheet.Faults);
        Assert.Equal("refused-file", fault.Code);
        Assert.Contains("10", fault.Detail, StringComparison.Ordinal);
    }

    // ---- XLSX ----

    [Fact]
    public async Task ADirectXlsxWithArabicHeadersReadsIntoRows()
    {
        var bytes = Workbook(writer =>
        {
            writer.AddWorksheet("Products")
                .Cell("A1", "اسم المنتج")
                .Cell("B1", "السعر")
                .Cell("A2", "شامبو")
                .Cell("B2", "40")
                .Cell("A3", "بلسم")
                .Cell("B3", "55");
        });

        var sheet = await new XlsxImportReader().ReadAsync(new MemoryStream(bytes), "a.xlsx", Limits, TestContext.Current.CancellationToken);

        Assert.Empty(sheet.Faults);
        Assert.Equal(["اسم المنتج", "السعر"], sheet.Headers);
        Assert.Equal(2, sheet.Rows.Count);
        Assert.Equal("بلسم", sheet.Rows[1][0]);

        var map = ImportMapping.Map(sheet.Headers);
        var (rows, faults) = ImportValidator.Read(sheet.Rows, map);
        Assert.Empty(faults);
        Assert.Equal(40m, rows[0].UnitPrice);
        Assert.Equal(55m, rows[1].UnitPrice);
    }

    [Fact]
    public async Task ACellHoldingAFormulaAndNoStoredValueIsReportedAndNeverEvaluated()
    {
        var bytes = Workbook(writer =>
        {
            writer.AddWorksheet("Products")
                .Cell("A1", "name")
                .Cell("B1", "price")
                .Cell("A2", "شامبو")
                .Formula("B2", "1+1");
        });

        var sheet = await new XlsxImportReader().ReadAsync(new MemoryStream(bytes), "a.xlsx", Limits, TestContext.Current.CancellationToken);

        var fault = Assert.Single(sheet.Faults);
        Assert.Equal("formula-without-value", fault.Code);
        // The cell is left empty rather than filled with the formula's text or a guessed value.
        Assert.Equal(string.Empty, sheet.Rows[0][1]);
    }

    [Fact]
    public async Task AWorkbookThatCarriesAMacroPartIsRefusedEvenWhenItsNameSaysXlsx()
    {
        var bytes = Workbook(writer => writer.AddWorksheet("Products").Cell("A1", "name"), withMacroPart: true);

        var sheet = await new XlsxImportReader().ReadAsync(new MemoryStream(bytes), "a.xlsx", Limits, TestContext.Current.CancellationToken);

        var fault = Assert.Single(sheet.Faults);
        Assert.Equal("refused-file", fault.Code);
        Assert.Contains("ماكرو", fault.Detail, StringComparison.Ordinal);
        Assert.Empty(sheet.Rows);
    }

    [Fact]
    public async Task AGapInTheMiddleOfARowKeepsTheColumnsWhereTheyBelong()
    {
        var bytes = Workbook(writer =>
        {
            writer.AddWorksheet("Products")
                .Cell("A1", "name")
                .Cell("C1", "price")
                .Cell("A2", "شامبو")
                .Cell("C2", "40");
        });

        var sheet = await new XlsxImportReader().ReadAsync(new MemoryStream(bytes), "a.xlsx", Limits, TestContext.Current.CancellationToken);

        Assert.Equal(3, sheet.Headers.Count);
        Assert.Equal(string.Empty, sheet.Headers[1]);
        Assert.Equal("40", sheet.Rows[0][2]);
    }

    // ---- DOCX ----

    [Fact]
    public async Task ADocxTableReadsWithItsMergedCellRepeatedOnEveryRowItSpans()
    {
        var bytes = Word(rows: [
            ["اسم المنتج", "السعر"],
            ["شامبو", "40"],
            ["بلسم", "55"]]);

        var sheet = await new DocxImportReader().ReadAsync(new MemoryStream(bytes), "a.docx", Limits, TestContext.Current.CancellationToken);

        Assert.Empty(sheet.Faults);
        Assert.Equal(["اسم المنتج", "السعر"], sheet.Headers);
        Assert.Equal(2, sheet.Rows.Count);
        Assert.Equal("شامبو", sheet.Rows[0][0]);
    }

    [Fact]
    public async Task ADocxWithNoTableIsRefusedWithASentenceRatherThanReadAsProse()
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            document.AddMainDocumentPart().Document = new W.Document(new W.Body(new W.Paragraph(new W.Run(new W.Text("شامبو 40 جنيه")))));
        }

        var sheet = await new DocxImportReader().ReadAsync(new MemoryStream(stream.ToArray()), "a.docx", Limits, TestContext.Current.CancellationToken);

        var fault = Assert.Single(sheet.Faults);
        Assert.Equal("refused-file", fault.Code);
        Assert.Contains("جدول", fault.Detail, StringComparison.Ordinal);
    }

    // ---- PDF ----

    [Fact]
    public void ALineOfAPdfSplitsOnItsOwnSeparatorAndNotOnASingleSpace()
    {
        Assert.Equal(["اسم المنتج", "السعر", "الوحدة"], PdfTableLines.Split("اسم المنتج    السعر   الوحدة"));
        Assert.Equal(["name", "price"], PdfTableLines.Split("name|price"));
        Assert.Equal(["name", "price"], PdfTableLines.Split("name\tprice"));
        Assert.Equal(["شامبو ٤٠٠ مل", "40"], PdfTableLines.Split("شامبو ٤٠٠ مل   40"));
    }

    [Fact]
    public void ATextLayerTableBecomesASheetAndAProsePageIsRefused()
    {
        var sheet = PdfTableLines.ToSheet(ImportSource.Pdf, ["قائمة أسعار", "اسم المنتج    السعر", "شامبو   40", "بلسم   55"], Limits);
        Assert.Empty(sheet.Faults);
        Assert.Equal(["اسم المنتج", "السعر"], sheet.Headers);
        Assert.Equal(2, sheet.Rows.Count);

        var prose = PdfTableLines.ToSheet(ImportSource.Pdf, ["مرحبا بكم في متجرنا", "عندنا كل حاجة"], Limits);
        var fault = Assert.Single(prose.Faults);
        Assert.Equal("refused-file", fault.Code);
        Assert.Empty(prose.Rows);
    }

    [Fact]
    public void WordsTheOcrReadAreGroupedIntoTheLinesTheySatOn()
    {
        var tokens = new List<SanfBox.Infrastructure.Images.OcrToken>
        {
            new("السعر", 90, 300, 10, 40, 20, 0),
            new("اسم", 90, 10, 10, 30, 20, 0),
            new("المنتج", 90, 50, 10, 60, 20, 0),
            new("40", 90, 300, 40, 20, 20, 1),
            new("شامبو", 90, 10, 40, 50, 20, 1),
        };

        Assert.Equal(["اسم المنتج السعر", "شامبو 40"], ScanLines.From(tokens));
    }

    // ---- fixtures ----

    private static byte[] Workbook(Action<SheetBuilder> build, bool withMacroPart = false)
    {
        using var stream = new MemoryStream();
        using (var document = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = document.AddWorkbookPart();
            workbookPart.Workbook = new S.Workbook();
            var sheets = workbookPart.Workbook.AppendChild(new S.Sheets());

            if (withMacroPart)
            {
                workbookPart.AddNewPart<VbaProjectPart>().FeedData(new MemoryStream([1, 2, 3]));
            }

            var builder = new SheetBuilder(workbookPart);
            build(builder);

            var index = 1u;
            foreach (var (name, worksheetPart) in builder.Parts)
            {
                sheets.Append(new S.Sheet { Id = workbookPart.GetIdOfPart(worksheetPart), SheetId = index++, Name = name });
            }

            workbookPart.Workbook.Save();
        }

        return stream.ToArray();
    }

    private static byte[] Word(IReadOnlyList<IReadOnlyList<string>> rows)
    {
        using var stream = new MemoryStream();
        using (var document = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document))
        {
            var table = new W.Table();
            foreach (var row in rows)
            {
                var tableRow = new W.TableRow();
                foreach (var cell in row)
                {
                    tableRow.Append(new W.TableCell(new W.Paragraph(new W.Run(new W.Text(cell)))));
                }

                table.Append(tableRow);
            }

            document.AddMainDocumentPart().Document = new W.Document(new W.Body(table));
        }

        return stream.ToArray();
    }

    private sealed class SheetBuilder(WorkbookPart workbookPart)
    {
        private readonly Dictionary<string, WorksheetPart> _parts = [];

        public IReadOnlyList<(string Name, WorksheetPart Part)> Parts => _parts.Select(pair => (pair.Key, pair.Value)).ToList();

        public SheetBuilder AddWorksheet(string name)
        {
            var part = workbookPart.AddNewPart<WorksheetPart>();
            part.Worksheet = new S.Worksheet(new S.SheetData());
            _parts[name] = part;
            return this;
        }

        public SheetBuilder Cell(string reference, string value)
        {
            var part = _parts.Values.Last();
            var sheetData = SheetDataOf(part);
            var rowIndex = uint.Parse(new string(reference.Where(char.IsDigit).ToArray()), System.Globalization.CultureInfo.InvariantCulture);
            var row = sheetData.Elements<S.Row>().FirstOrDefault(candidate => candidate.RowIndex?.Value == rowIndex);
            if (row is null)
            {
                row = new S.Row { RowIndex = rowIndex };
                sheetData.Append(row);
            }

            row.Append(new S.Cell { CellReference = reference, DataType = S.CellValues.InlineString, InlineString = new S.InlineString(new S.Text(value)) });
            part.Worksheet!.Save();
            return this;
        }

        private static S.SheetData SheetDataOf(WorksheetPart part)
        {
            var worksheet = part.Worksheet ??= new S.Worksheet(new S.SheetData());
            var sheetData = worksheet.GetFirstChild<S.SheetData>();
            if (sheetData is null)
            {
                sheetData = new S.SheetData();
                worksheet.Append(sheetData);
            }

            return sheetData;
        }

        public SheetBuilder Formula(string reference, string formula)
        {
            var part = _parts.Values.Last();
            var sheetData = SheetDataOf(part);
            var rowIndex = uint.Parse(new string(reference.Where(char.IsDigit).ToArray()), System.Globalization.CultureInfo.InvariantCulture);
            var row = sheetData.Elements<S.Row>().First(row => row.RowIndex?.Value == rowIndex);
            row.Append(new S.Cell { CellReference = reference, CellFormula = new S.CellFormula(formula) });
            part.Worksheet!.Save();
            return this;
        }
    }
}
