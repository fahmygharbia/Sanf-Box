using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Exporting;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Documents;

/// <summary>
/// The workbook a merchant filters. What only reading the produced file can show: the code and the category are columns of their
/// own rather than one label, the filter covers the header and every row, a product whose name looks like a formula stays text,
/// and the cover says what the file is in the same absolute date the documents print.
/// </summary>
public sealed class XlsxPackWriterTests
{
    private static readonly Dictionary<string, byte[]> NoPictures = new(StringComparer.Ordinal);

    private static async Task<byte[]> WorkbookAsync(SanfBoxDocument? document = null) =>
        await new PackWriter().WriteAsync(document ?? PackFixture.Document(), NoPictures, PackFormat.Xlsx, CancellationToken.None);

    private static SpreadsheetDocument Open(byte[] bytes) =>
        SpreadsheetDocument.Open(new MemoryStream(bytes), false);

    private static SheetData SheetNamed(SpreadsheetDocument package, string name)
    {
        var workbook = package.WorkbookPart!.Workbook!;
        var sheets = workbook.Sheets ?? throw new InvalidOperationException("the workbook has no sheet list");
        var sheet = sheets.Elements<Sheet>().Single(candidate => candidate.Name == name);
        var part = package.WorkbookPart.GetPartById(sheet.Id!) as WorksheetPart
            ?? throw new InvalidOperationException($"no sheet called {name}");
        return part.Worksheet!.GetFirstChild<SheetData>()!;
    }

    private static string[] Texts(Row row) => row.Elements<Cell>()
        .Select(cell => cell.InlineString?.Text?.Text ?? cell.CellValue?.Text ?? string.Empty)
        .ToArray();

    [Fact]
    public async Task TheCodeAndTheCategoryAreColumnsOfTheirOwn()
    {
        using var package = Open(await WorkbookAsync());
        var rows = SheetNamed(package, "المنتجات").Elements<Row>().ToList();

        var header = Texts(rows[0]);
        var code = Array.IndexOf(header, "الكود");
        var category = Array.IndexOf(header, "التصنيف");

        Assert.True(code >= 0, "the workbook has no column of its own for the code");
        Assert.True(category >= 0, "the workbook has no column of its own for the category");
        Assert.NotEqual(code, category);
        Assert.False(string.IsNullOrWhiteSpace(Texts(rows[1])[code]));
    }

    [Fact]
    public async Task TheReadColumnIsTheDayTheRowWasReadAndNotTheDayTheFileWasBuilt()
    {
        var built = new DateTimeOffset(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);
        var read = new DateTimeOffset(2026, 12, 10, 21, 5, 0, TimeSpan.Zero);
        var fixture = PackFixture.Document();
        var document = fixture with
        {
            GeneratedAt = built,
            Products = [fixture.Products[0] with { ObservedAt = read }],
        };

        using var package = Open(await WorkbookAsync(document));
        var rows = SheetNamed(package, "المنتجات").Elements<Row>().ToList();
        var column = Array.IndexOf(Texts(rows[0]), "قُرئ في");

        Assert.True(column >= 0, "the workbook has no column for the day the row was read");
        Assert.Equal(ExportDates.At(read, ExportDates.Zone), Texts(rows[1])[column]);
        Assert.NotEqual(ExportDates.At(built, ExportDates.Zone), Texts(rows[1])[column]);
    }

    [Fact]
    public async Task ARowWithNoRecordedReadPrintsADashRatherThanTheDayTheFileWasBuilt()
    {
        var fixture = PackFixture.Document();
        var document = fixture with
        {
            GeneratedAt = new DateTimeOffset(2026, 12, 17, 9, 30, 0, TimeSpan.Zero),
            Products = [fixture.Products[0] with { ObservedAt = null }],
        };

        using var package = Open(await WorkbookAsync(document));
        var rows = SheetNamed(package, "المنتجات").Elements<Row>().ToList();
        var column = Array.IndexOf(Texts(rows[0]), "قُرئ في");

        Assert.True(column >= 0, "the workbook has no column for the day the row was read");
        Assert.Equal("—", Texts(rows[1])[column]);
    }

    [Fact]
    public async Task TheFilterCoversTheHeaderAndEveryRow()
    {
        using var package = Open(await WorkbookAsync());
        var sheet = SheetNamed(package, "المنتجات");
        var filter = sheet.Parent!.Elements<AutoFilter>().Single();

        // The last column is derived from the header rather than written down: a column added to the sheet is a column the filter
        // must cover, and a hardcoded letter turns that into a red build for the wrong reason.
        var rows = sheet.Elements<Row>().ToList();
        var lastColumn = (char)('A' + Texts(rows[0]).Length - 1);
        Assert.Equal($"A1:{lastColumn}{rows.Count}", filter.Reference!.Value);
    }

    [Fact]
    public async Task AProductNameThatLooksLikeAFormulaStaysText()
    {
        var document = PackFixture.Document();
        var first = document.Products[0];
        document = document with { Products = [first with { Name = "=SUM(A1:A9)" }] };

        using var package = Open(await WorkbookAsync(document));
        var row = SheetNamed(package, "المنتجات").Elements<Row>().Skip(1).First();
        var name = row.Elements<Cell>().First();

        Assert.Equal(CellValues.InlineString, name.DataType!.Value);
        Assert.Equal("=SUM(A1:A9)", name.InlineString!.Text!.Text);
        Assert.Null(name.CellFormula);
    }

    [Fact]
    public async Task TheCoverSaysWhatTheFileIsInTheSameAbsoluteDate()
    {
        var document = PackFixture.Document();
        using var package = Open(await WorkbookAsync(document));
        var cover = SheetNamed(package, "الغلاف").Elements<Row>().Select(Texts).ToList();

        var supplier = cover.Single(row => row[0] == "المورد");
        Assert.Equal(document.Supplier.Title, supplier[1]);

        var window = cover.Single(row => row[0] == "الأيام المغطاة");
        Assert.Equal(ExportDates.Window(document.Window.From, document.Window.To, ExportDates.Zone), window[1]);

        var generated = cover.Single(row => row[0] == "اتبنى");
        Assert.Equal(ExportDates.At(document.GeneratedAt, ExportDates.Zone), generated[1]);
        Assert.DoesNotContain(generated[1], character => character is >= '0' and <= '9');
    }
}
