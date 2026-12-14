using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using SkiaSharp;
using SupplierPack.Domain.Catalogue;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace SupplierPack.Documents;

/// <summary>
/// The .docx the merchant can open and edit. Right to left throughout, the same eleven columns as the
/// PDF, and a picture in every row that has one.
/// </summary>
public sealed class DocxPackWriter
{
    private const string Font = "Arial";

    private static readonly (string Header, int Width)[] Columns =
    [
        ("#", 500),
        ("الصورة", 800),
        ("اسم المنتج", 2400),
        ("الكود", 800),
        ("التصنيف", 900),
        ("سعر الوحدة", 800),
        ("سعر الكرتونة", 800),
        ("قطع/كرتونة", 700),
        ("المتاح", 700),
        ("المصدر", 800),
        ("الحالة", 600),
    ];

    public byte[] Write(SupplierPackDocument document, IReadOnlyDictionary<string, byte[]> pictures)
    {
        ArgumentNullException.ThrowIfNull(document);

        using var stream = new MemoryStream();
        using (var package = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true))
        {
            var main = package.AddMainDocumentPart();
            main.Document = new Document();
            var body = main.Document.AppendChild(new Body());

            AddCover(main, body, document);
            body.AppendChild(PageBreak());
            AddTable(main, body, document, pictures);
            body.AppendChild(SectionProperties());
        }

        return stream.ToArray();
    }

    private static void AddCover(MainDocumentPart main, Body body, SupplierPackDocument document)
    {
        body.AppendChild(Paragraph(PackText.Title, 40, bold: true));
        body.AppendChild(Paragraph(PackText.Site, 18));
        body.AppendChild(Paragraph(PackText.SupplierLine(document.Supplier), 28, bold: true));
        body.AppendChild(LinkedParagraph(main, PackText.SourceLine(document.Supplier), PackText.ChannelUrl(document.Supplier), 22));

        foreach (var contact in PackText.ContactLinks(document.Supplier))
        {
            body.AppendChild(contact.Url is { } url
                ? LinkedParagraph(main, contact.Text, url, 22)
                : Paragraph(contact.Text, 22));
        }

        body.AppendChild(Paragraph(string.Empty, 18));
        body.AppendChild(Paragraph(PackText.StatsLine(document), 22, bold: true));
        body.AppendChild(Paragraph(PackText.WindowLine(document), 18));
        body.AppendChild(Paragraph(string.Empty, 18));
        body.AppendChild(Paragraph(PackText.Legend(), 18));
    }

    private static void AddTable(
        MainDocumentPart main,
        Body body,
        SupplierPackDocument document,
        IReadOnlyDictionary<string, byte[]> pictures)
    {
        var table = new Table();
        var properties = new TableProperties(
            new TableStyle { Val = "TableGrid" },
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new BiDiVisual(),
            new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4 },
                new BottomBorder { Val = BorderValues.Single, Size = 4 },
                new LeftBorder { Val = BorderValues.Single, Size = 4 },
                new RightBorder { Val = BorderValues.Single, Size = 4 },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4 },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 4 }));

        var grid = new TableGrid();
        foreach (var column in Columns)
        {
            grid.AppendChild(new GridColumn { Width = column.Width.ToString(CultureInfo.InvariantCulture) });
        }

        table.AppendChild(properties);
        table.AppendChild(grid);
        table.AppendChild(HeaderRow());

        foreach (var product in document.Products)
        {
            var row = new TableRow();
            row.AppendChild(TextCell(product.Position.ToString(CultureInfo.InvariantCulture)));
            row.AppendChild(ImageCell(main, product.ImageUrl, pictures));
            row.AppendChild(TextCell(product.Name ?? "—", bold: true));
            row.AppendChild(TextCell(product.Sku ?? "—"));
            row.AppendChild(TextCell("—"));
            row.AppendChild(TextCell(PackText.Price(product.UnitPrice)));
            row.AppendChild(TextCell(PackText.Price(product.CartonPrice)));
            row.AppendChild(TextCell(PackText.Number(product.UnitsPerCarton)));
            row.AppendChild(TextCell(product.AvailabilityText));
            row.AppendChild(LinkCell(main, product.SourceText, product.Permalink));
            row.AppendChild(TextCell(PackText.Status(product.Status)));
            table.AppendChild(row);
        }

        body.AppendChild(table);
    }

    private static TableRow HeaderRow()
    {
        var row = new TableRow(new TableRowProperties(new TableHeader()));
        foreach (var column in Columns)
        {
            var cell = new TableCell(new TableCellProperties(
                new Shading { Fill = "0F4C81", Val = ShadingPatternValues.Clear },
                new TableCellWidth { Type = TableWidthUnitValues.Auto }));
            cell.AppendChild(Paragraph(column.Header, 18, bold: true, light: true));
            row.AppendChild(cell);
        }

        return row;
    }

    private static TableCell TextCell(string text, bool bold = false)
    {
        var cell = new TableCell(new TableCellProperties(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }));
        cell.AppendChild(Paragraph(text, 18, bold));
        return cell;
    }

    private static TableCell LinkCell(MainDocumentPart main, string text, string url)
    {
        var cell = new TableCell(new TableCellProperties(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }));
        cell.AppendChild(LinkedParagraph(main, text, url, 16));
        return cell;
    }

    /// <summary>A paragraph that opens a link when clicked. The relationship lives on the main part.</summary>
    private static Paragraph LinkedParagraph(MainDocumentPart main, string text, string url, int halfPoints)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return Paragraph(text, halfPoints);
        }

        var relationship = main.AddHyperlinkRelationship(uri, true);
        var run = new Run();
        var properties = new RunProperties(
            new RunFonts { Ascii = Font, HighAnsi = Font, ComplexScript = Font },
            new FontSize { Val = halfPoints.ToString(CultureInfo.InvariantCulture) },
            new FontSizeComplexScript { Val = halfPoints.ToString(CultureInfo.InvariantCulture) },
            new Color { Val = "0F4C81" },
            new Underline { Val = UnderlineValues.Single },
            new Languages { Bidi = "ar-EG" });
        run.AppendChild(properties);
        run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });

        var paragraph = new Paragraph(new ParagraphProperties(new BiDi(), new Justification { Val = JustificationValues.Right }));
        paragraph.AppendChild(new Hyperlink(run) { History = true, Id = relationship.Id });
        return paragraph;
    }

    private static TableCell ImageCell(MainDocumentPart main, string? url, IReadOnlyDictionary<string, byte[]> pictures)
    {
        var cell = new TableCell(new TableCellProperties(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }));
        if (url is null || !pictures.TryGetValue(url, out var bytes))
        {
            cell.AppendChild(Paragraph("—", 18));
            return cell;
        }

        var (width, height) = PerceptualHasherForDocuments.Size(bytes);
        if (width == 0 || height == 0)
        {
            cell.AppendChild(Paragraph("—", 18));
            return cell;
        }

        const long targetWidthEmu = 500_000L; // about 14 mm
        var ratio = (double)height / width;
        var widthEmu = targetWidthEmu;
        var heightEmu = Math.Min((long)(targetWidthEmu * ratio), 900_000L);

        var imagePart = main.AddImagePart(ImagePartType.Jpeg);
        using (var imageStream = new MemoryStream(bytes))
        {
            imagePart.FeedData(imageStream);
        }

        var relationshipId = main.GetIdOfPart(imagePart);
        var element = Drawing(relationshipId, widthEmu, heightEmu);
        var paragraph = new Paragraph(new ParagraphProperties(new BiDi(), new Justification { Val = JustificationValues.Center }));
        var run = new Run(element);
        if (Uri.TryCreate(url, UriKind.Absolute, out var target))
        {
            var link = main.AddHyperlinkRelationship(target, true);
            paragraph.AppendChild(new Hyperlink(run) { History = true, Id = link.Id });
        }
        else
        {
            paragraph.AppendChild(run);
        }

        cell.AppendChild(paragraph);
        return cell;
    }

    private static Drawing Drawing(string relationshipId, long widthEmu, long heightEmu)
    {
        return new Drawing(
            new DW.Inline(
                new DW.Extent { Cx = widthEmu, Cy = heightEmu },
                new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                new DW.DocProperties { Id = 1U, Name = "Product picture" },
                new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(
                    new A.GraphicData(
                        new PIC.Picture(
                            new PIC.NonVisualPictureProperties(
                                new PIC.NonVisualDrawingProperties { Id = 0U, Name = "picture.jpg" },
                                new PIC.NonVisualPictureDrawingProperties()),
                            new PIC.BlipFill(
                                new A.Blip { Embed = relationshipId },
                                new A.Stretch(new A.FillRectangle())),
                            new PIC.ShapeProperties(
                                new A.Transform2D(
                                    new A.Offset { X = 0L, Y = 0L },
                                    new A.Extents { Cx = widthEmu, Cy = heightEmu }),
                                new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                    { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
            { DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U });
    }

    private static Paragraph Paragraph(string text, int halfPoints, bool bold = false, bool light = false)
    {
        var properties = new ParagraphProperties(new BiDi(), new Justification { Val = JustificationValues.Right });
        var run = new Run();
        var runProperties = new RunProperties(
            new RunFonts { Ascii = Font, HighAnsi = Font, ComplexScript = Font },
            new FontSize { Val = halfPoints.ToString(CultureInfo.InvariantCulture) },
            new FontSizeComplexScript { Val = halfPoints.ToString(CultureInfo.InvariantCulture) },
            new Languages { Bidi = "ar-EG" });
        if (bold)
        {
            runProperties.AppendChild(new Bold());
            runProperties.AppendChild(new BoldComplexScript());
        }

        if (light)
        {
            runProperties.AppendChild(new Color { Val = "FFFFFF" });
        }

        run.AppendChild(runProperties);
        run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        var paragraph = new Paragraph(properties);
        paragraph.AppendChild(run);
        return paragraph;
    }

    private static Paragraph PageBreak()
    {
        var run = new Run(new Break { Type = BreakValues.Page });
        return new Paragraph(run);
    }

    private static SectionProperties SectionProperties() => new(
        new BiDi(),
        new PageSize { Width = 16838U, Height = 11906U, Orient = PageOrientationValues.Landscape },
        new PageMargin { Top = 720, Right = 720U, Bottom = 720, Left = 720U, Header = 360U, Footer = 360U, Gutter = 0U });
}
