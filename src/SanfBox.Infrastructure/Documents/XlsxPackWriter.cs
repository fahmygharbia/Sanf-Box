using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Exporting;

namespace SanfBox.Infrastructure.Documents;

/// <summary>
/// The workbook form of a pack: one sheet of products a merchant can filter, and a cover sheet that says what the file is.
///
/// Two rules shape it. Every text cell is an inline string, so a product name that begins with "=" or "+" is text and never a
/// formula - a supplier's own words must not be able to run in a buyer's spreadsheet. And the columns are the facts separately:
/// the code and the category are columns of their own rather than one label, because filtering on them is the reason a merchant
/// wants a sheet at all.
/// </summary>
public sealed class XlsxPackWriter
{
    /// <summary>The columns, in order, and the width each one gets. The header is what the merchant filters by.</summary>
    private static readonly (string Header, double Width)[] Columns =
    [
        ("المنتج", 42),
        ("الكود", 16),
        ("التصنيف", 18),
        ("سعر الوحدة", 15),
        ("سعر الكرتونة", 17),
        ("الوحدات في الكرتونة", 20),
        ("المتاح", 14),
        ("المصدر", 34),
        ("نُشر في", 22),
        ("قُرئ في", 22),
    ];

    public byte[] Write(SanfBoxDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var stream = new MemoryStream();
        using (var package = SpreadsheetDocument.Create(stream, SpreadsheetDocumentType.Workbook))
        {
            var workbookPart = package.AddWorkbookPart();
            workbookPart.Workbook = new Workbook();

            var sheets = new Sheets();
            workbookPart.Workbook.AppendChild(sheets);

            var products = AddSheet(workbookPart, sheets, "المنتجات", 1);
            WriteProducts(products, document);
            PrintLayout(products.Worksheet!, freezeHeaderRow: true);
            var cover = AddSheet(workbookPart, sheets, "الغلاف", 2);
            WriteCover(cover, document);
            PrintLayout(cover.Worksheet!, freezeHeaderRow: false);

            // The header repeats on every printed page, which is the difference between a second page and a page of anonymous numbers.
            workbookPart.Workbook.AppendChild(new DefinedNames(
                new DefinedName("_xlnm.Print_Titles") { LocalSheetId = 0U, Text = "'المنتجات'!$1:$1" }));

            workbookPart.Workbook.Save();
        }

        return stream.ToArray();
    }

    /// <summary>
    /// How the sheet prints and scrolls. A merchant's first act with a price list is either to scroll it or to print it, and both go
    /// wrong without this: the header row scrolls away, and ten columns fall across four portrait pages with three on each. Landscape,
    /// fitted to one page wide, with the header repeated on every page and held still on screen.
    /// </summary>
    private static void PrintLayout(Worksheet sheet, bool freezeHeaderRow)
    {
        sheet.InsertAt(new SheetProperties { PageSetupProperties = new PageSetupProperties { FitToPage = true } }, 0);
        sheet.Append(new PageMargins { Left = 0.4D, Right = 0.4D, Top = 0.6D, Bottom = 0.6D, Header = 0.3D, Footer = 0.3D });
        sheet.Append(new PageSetup
        {
            PaperSize = 9,
            Orientation = OrientationValues.Landscape,
            FitToWidth = 1,
            FitToHeight = 0,
        });

        // The sheet is Arabic, so the sheet itself says so: without this a merchant's Excel opens it left to right and the first
        // column - the product - lands on the wrong edge of an Arabic price list.
        var views = new SheetViews(new SheetView { WorkbookViewId = 0, RightToLeft = true });
        var view = views.GetFirstChild<SheetView>()!;
        if (freezeHeaderRow)
        {
            view.Append(new Pane
            {
                VerticalSplit = 1,
                TopLeftCell = "A2",
                ActivePane = PaneValues.BottomLeft,
                State = PaneStateValues.Frozen,
            });
        }

        sheet.InsertAfter(views, sheet.GetFirstChild<SheetProperties>());
    }

    private static WorksheetPart AddSheet(WorkbookPart workbookPart, Sheets sheets, string name, uint id)
    {
        var part = workbookPart.AddNewPart<WorksheetPart>();
        part.Worksheet = new Worksheet(new SheetData());
        sheets.Append(new Sheet
        {
            Id = workbookPart.GetIdOfPart(part),
            SheetId = id,
            Name = name,
        });

        return part;
    }

    private static void WriteProducts(WorksheetPart part, SanfBoxDocument document)
    {
        var sheet = part.Worksheet!;
        var data = sheet.GetFirstChild<SheetData>()!;
        var zone = ExportDates.Zone;

        var header = new Row { RowIndex = 1 };
        for (var column = 0; column < Columns.Length; column++)
        {
            header.Append(TextCell(Reference(column, 1), Columns[column].Header));
        }

        data.Append(header);

        uint rowIndex = 1;
        foreach (var product in document.Products)
        {
            rowIndex++;
            var row = new Row { RowIndex = rowIndex };

            row.Append(TextCell(Reference(0, rowIndex), product.Name ?? "—"));
            row.Append(TextCell(Reference(1, rowIndex), product.Sku ?? "—"));
            row.Append(TextCell(Reference(2, rowIndex), PackText.Category(product.Category)));
            row.Append(TextCell(Reference(3, rowIndex), PackText.Price(product.UnitPrice)));
            row.Append(TextCell(Reference(4, rowIndex), PackText.Price(product.CartonPrice)));
            row.Append(NumberCell(Reference(5, rowIndex), product.UnitsPerCarton));
            row.Append(TextCell(Reference(6, rowIndex), product.AvailabilityText));
            row.Append(TextCell(Reference(7, rowIndex), product.SourceText));
            row.Append(TextCell(Reference(8, rowIndex), ExportDates.At(product.PublishedAt, zone)));
            row.Append(TextCell(Reference(9, rowIndex), PackText.ReadLine(product)));

            data.Append(row);
        }

        // The filter covers the header and every row: a merchant's first act on a sheet is to narrow it.
        sheet.Append(new AutoFilter { Reference = $"A1:{Reference(Columns.Length - 1, rowIndex)}" });

        var columns = new Columns();
        for (var column = 0; column < Columns.Length; column++)
        {
            columns.Append(new Column
            {
                Min = (uint)(column + 1),
                Max = (uint)(column + 1),
                Width = Columns[column].Width,
                CustomWidth = true,
            });
        }

        sheet.InsertBefore(columns, data);
    }

    private static void WriteCover(WorksheetPart part, SanfBoxDocument document)
    {
        var data = part.Worksheet!.GetFirstChild<SheetData>()!;
        var zone = ExportDates.Zone;

        // Two columns of facts, each wide enough for its own words: at the default width the label overflows into the value and the
        // two print on top of each other, which is how a cover sheet stops being readable at all.
        var columns = new Columns(
            new Column { Min = 1U, Max = 1U, Width = 22D, CustomWidth = true },
            new Column { Min = 2U, Max = 2U, Width = 52D, CustomWidth = true });
        part.Worksheet!.InsertBefore(columns, data);

        var facts = new (string Label, string Value)[]
        {
            ("المورد", document.Supplier.Title),
            ("الأيام المغطاة", ExportDates.Window(document.Window.From, document.Window.To, zone)),
            ("عدد المنتجات", PackText.Number(document.Products.Count)),
            ("اتبنى", ExportDates.Generated(document.GeneratedAt, zone).Replace("اتبنى ", string.Empty, StringComparison.Ordinal)),
            ("العملة", PackText.CurrencyWord(document.Currency)),
            ("قراءة المصدر", PackText.Coverage(document)),
        };

        uint rowIndex = 0;
        foreach (var (label, value) in facts)
        {
            // A label with nothing after it is a question the cover asks and does not answer, so a fact the document does not carry
            // is left out rather than printed as a blank row.
            if (string.IsNullOrWhiteSpace(value))
            {
                continue;
            }

            rowIndex++;
            var row = new Row { RowIndex = rowIndex };
            row.Append(TextCell(Reference(0, rowIndex), label));
            row.Append(TextCell(Reference(1, rowIndex), value));
            data.Append(row);
        }
    }

    /// <summary>
    /// A text cell, always. Inline strings cannot be formulas, which is what keeps a product called "=SUM(A1:A9)" a product.
    /// </summary>
    private static Cell TextCell(string reference, string value) => new()
    {
        CellReference = reference,
        DataType = CellValues.InlineString,
        InlineString = new InlineString(new Text(value) { Space = SpaceProcessingModeValues.Preserve }),
    };

    private static Cell NumberCell(string reference, int? value) => value is { } number
        ? new Cell
        {
            CellReference = reference,
            DataType = CellValues.Number,
            CellValue = new CellValue(number.ToString(CultureInfo.InvariantCulture)),
        }
        : TextCell(reference, "—");

    /// <summary>A1-style reference. One function, so a column and its letter cannot drift apart.</summary>
    private static string Reference(int column, uint row) =>
        string.Concat((char)('A' + column), row.ToString(CultureInfo.InvariantCulture));
}
