using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using SkiaSharp;
using SanfBox.Domain.Catalogue;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace SanfBox.Infrastructure.Documents;

/// <summary>
/// The .docx the merchant can open and edit. Right to left throughout, the same eleven columns as the
/// PDF, and a picture in every row that has one.
/// </summary>
public sealed class DocxPackWriter
{
    private const string Font = "Arial";

    public byte[] Write(SanfBoxDocument document, IReadOnlyDictionary<string, byte[]> pictures)
    {
        ArgumentNullException.ThrowIfNull(document);

        // The same characters the PDF cannot draw are dropped here too, so both files say the same thing.
        document = FontSafe.Document(document);

        using var stream = new MemoryStream();
        using (var package = WordprocessingDocument.Create(stream, WordprocessingDocumentType.Document, true))
        {
            var main = package.AddMainDocumentPart();
            main.Document = new Document();
            var body = main.Document.AppendChild(new Body());

            AddCover(main, body, document);
            body.AppendChild(PageBreak());
            AddBlocks(main, body, document, pictures);
            body.AppendChild(SectionProperties());
        }

        return stream.ToArray();
    }

    private static void AddCover(MainDocumentPart main, Body body, SanfBoxDocument document)
    {
        body.AppendChild(Paragraph(PackText.Title, 18, light: false, center: true, grey: true));
        body.AppendChild(Paragraph(PackText.SupplierLine(document.Supplier), 44, bold: true, center: true));

        body.AppendChild(Paragraph(PackText.SupplierMeta(document.Supplier), 20, center: true, grey: true));

        if (PackText.Coverage(document) is { Length: > 0 } coverage)
        {
            body.AppendChild(Paragraph(coverage, 18, center: true, grey: true));
        }

        if (document.Supplier.AgentDirectedNote is { Length: > 0 } agentNote)
        {
            body.AppendChild(Paragraph(agentNote, 16, center: true, grey: true));
        }

        foreach (var contact in PackText.ContactLinks(document.Supplier))
        {
            body.AppendChild(contact.Url is { } url
                ? LinkedParagraph(main, contact.Text, url, 20, center: true)
                : Paragraph(contact.Text, 20, center: true, grey: true));
        }

        body.AppendChild(StatsTable(document));
        body.AppendChild(Rule());

        body.AppendChild(LinkedParagraph(
            main,
            PackText.SourcePrefix(document.Supplier) + PackText.ChannelUrl(document.Supplier) + "  ·  آخر تحديث " + document.GeneratedAt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            PackText.ChannelUrl(document.Supplier),
            15,
            center: true));
        body.AppendChild(Paragraph(PackText.ModeLine(document.Mode), 15, center: true, grey: true));
        body.AppendChild(Paragraph(PackText.Legend(), 15, center: true, grey: true));
        body.AppendChild(Paragraph(PackText.OrderLegend(), 15, center: true, grey: true));
    }

    private static Table StatsTable(SanfBoxDocument document)
    {
        var table = new Table(new TableProperties(
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new BiDiVisual(),
            new TableBorders(
                new TopBorder { Val = BorderValues.None },
                new BottomBorder { Val = BorderValues.None },
                new LeftBorder { Val = BorderValues.None },
                new RightBorder { Val = BorderValues.None },
                new InsideHorizontalBorder { Val = BorderValues.None },
                new InsideVerticalBorder { Val = BorderValues.None })));

        var row = new TableRow();
        foreach (var (value, label) in new[]
        {
            (PackText.Number(document.Stats.Products), "منتج"),
            (PackText.Number(document.Stats.PostsRead), "بوست اتقرأ"),
            (PackText.Number(document.Stats.DuplicatesCollapsed), "بوست اتلم كتكرار"),
            (PackText.CurrencyWord(document.Currency), "العملة"),
        })
        {
            var cell = new TableCell(new TableCellProperties(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }));
            cell.AppendChild(Paragraph(value, 34, bold: true, center: true));
            cell.AppendChild(Paragraph(label, 16, center: true, grey: true));
            row.AppendChild(cell);
        }

        table.AppendChild(row);
        return table;
    }

    private static Paragraph Rule()
    {
        var properties = new ParagraphProperties(
            new BiDi(),
            new ParagraphBorders(new BottomBorder { Val = BorderValues.Single, Size = 6, Color = "D5DDE5" }));
        return new Paragraph(properties);
    }
    /// <summary>
    /// One product per card, portrait, drawn the way the PDF draws it: a header band with the row
    /// number, the name and the status, a rule, then the labelled groups on the right where the reading
    /// starts, the picture at the left edge, and the post's full URL closing the card.
    /// </summary>
    private static void AddBlocks(
        MainDocumentPart main,
        Body body,
        SanfBoxDocument document,
        IReadOnlyDictionary<string, byte[]> pictures)
    {
        foreach (var product in document.Products)
        {
            var table = new Table(new TableProperties(
                new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
                new TableLayout { Type = TableLayoutValues.Fixed },
                new BiDiVisual(),
                new TableBorders(
                    new TopBorder { Val = BorderValues.Single, Size = 4, Color = "D5DDE5" },
                    new BottomBorder { Val = BorderValues.Single, Size = 4, Color = "D5DDE5" },
                    new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "D5DDE5" },
                    new RightBorder { Val = BorderValues.Single, Size = 4, Color = "D5DDE5" },
                    new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = "D5DDE5" },
                    new InsideVerticalBorder { Val = BorderValues.None })));

            table.AppendChild(new TableGrid(
                new GridColumn { Width = "2600" },
                new GridColumn { Width = "2500" },
                new GridColumn { Width = "2300" },
                new GridColumn { Width = "2200" }));

            // Header band, across the whole card.
            var headerCell = new TableCell(new TableCellProperties(
                new GridSpan { Val = 4 },
                new Shading { Fill = "F2F5F9", Val = ShadingPatternValues.Clear },
                new TableCellMargin(
                    new TopMargin { Width = "120", Type = TableWidthUnitValues.Dxa },
                    new BottomMargin { Width = "120", Type = TableWidthUnitValues.Dxa },
                    new LeftMargin { Width = "140", Type = TableWidthUnitValues.Dxa },
                    new RightMargin { Width = "140", Type = TableWidthUnitValues.Dxa })));
            headerCell.AppendChild(HeaderLine(product));
            table.AppendChild(new TableRow(new TableRowProperties(new CantSplit()), headerCell));

            // Body: prices first so they sit at the right edge, then stock, then the product data, then
            // the picture, which a bidi table puts at the left edge.
            var bodyRow = new TableRow(new TableRowProperties(new CantSplit()),
                GroupCell("الأسعار", ("سعر الوحدة", PackText.Price(product.UnitPrice), true), ("سعر الكرتونة", PackText.Price(product.CartonPrice), false)),
                GroupCell("المخزون", ("قطع/كرتونة", PackText.Number(product.UnitsPerCarton), false), ("الكمية", PackText.Number(product.Quantity), false), ("مكرر", PackText.Number(product.RepostCount), false)),
                GroupCell("بيانات المنتج", ("الكود", product.Sku ?? "—", false), ("التصنيف", PackText.Category(product.Category), false), ("المتاح", product.AvailabilityText, false)),
                PictureCell(main, product.ImageUrl, pictures));
            table.AppendChild(bodyRow);

            // Footer: the post's own address, on a line of its own.
            var footerCell = new TableCell(new TableCellProperties(
                new GridSpan { Val = 4 },
                new TableCellMargin(
                    new TopMargin { Width = "0", Type = TableWidthUnitValues.Dxa },
                    new BottomMargin { Width = "140", Type = TableWidthUnitValues.Dxa },
                    new LeftMargin { Width = "140", Type = TableWidthUnitValues.Dxa },
                    new RightMargin { Width = "140", Type = TableWidthUnitValues.Dxa })));
            footerCell.AppendChild(LinkedParagraph(main, product.Permalink, product.Permalink, 20));
            table.AppendChild(new TableRow(new TableRowProperties(new CantSplit()), footerCell));

            body.AppendChild(table);
            body.AppendChild(Paragraph(string.Empty, 10));
        }
    }

    private static Paragraph HeaderLine(ProductEntry product)
    {
        var paragraph = new Paragraph(new ParagraphProperties(new BiDi(), new Justification { Val = JustificationValues.Start }));
        paragraph.AppendChild(TextRun(PackText.Number(product.Position) + "  ", 16, grey: true));
        paragraph.AppendChild(TextRun(product.Name ?? "—", 34, bold: true));
        paragraph.AppendChild(TextRun("   " + PackText.Status(product.Status), 16, grey: true));
        return KeepWithNext(paragraph);
    }

    /// <summary>One labelled group of a card: a small title, then its fields.</summary>
    private static TableCell GroupCell(string title, params (string Label, string Value, bool Bold)[] fields)
    {
        var cell = new TableCell(new TableCellProperties(
            new TableCellMargin(
                new TopMargin { Width = "140", Type = TableWidthUnitValues.Dxa },
                new BottomMargin { Width = "140", Type = TableWidthUnitValues.Dxa },
                new LeftMargin { Width = "120", Type = TableWidthUnitValues.Dxa },
                new RightMargin { Width = "120", Type = TableWidthUnitValues.Dxa }),
            new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Top }));

        cell.AppendChild(KeepWithNext(Paragraph(title, 15, bold: true)));
        foreach (var (label, value, bold) in fields)
        {
            var paragraph = new Paragraph(new ParagraphProperties(new BiDi(), new Justification { Val = JustificationValues.Start }));
            paragraph.AppendChild(TextRun(label + " ", 14, grey: true));
            paragraph.AppendChild(TextRun(value, bold ? 22 : 18, bold: bold));
            cell.AppendChild(KeepWithNext(paragraph));
        }

        return cell;
    }

    /// <summary>The picture cell, centred in its column, linked to the post like the PDF's.</summary>
    private static TableCell PictureCell(MainDocumentPart main, string? url, IReadOnlyDictionary<string, byte[]> pictures)
    {
        var cell = ImageCell(main, url, pictures);
        cell.PrependChild(new TableCellProperties(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }));
        return cell;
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
    private static Paragraph LinkedParagraph(MainDocumentPart main, string text, string url, int halfPoints, bool center = false)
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

        var paragraph = new Paragraph(new ParagraphProperties(new BiDi(), new Justification { Val = center ? JustificationValues.Center : JustificationValues.Start }));
        paragraph.AppendChild(new Hyperlink(run) { History = true, Id = relationship.Id });
        return paragraph;
    }

    private static TableCell ImageCell(MainDocumentPart main, string? url, IReadOnlyDictionary<string, byte[]> pictures)
    {
        var cell = new TableCell(new TableCellProperties(new TableCellVerticalAlignment { Val = TableVerticalAlignmentValues.Center }));
        if (url is null || !pictures.TryGetValue(url, out var bytes))
        {
            cell.AppendChild(KeepWithNext(Paragraph("—", 18)));
            return cell;
        }

        var (width, height) = PerceptualHasherForDocuments.Size(bytes);
        if (width == 0 || height == 0)
        {
            cell.AppendChild(Paragraph("—", 18));
            return cell;
        }

        const long targetWidthEmu = 950_000L; // about 26 mm
        var ratio = (double)height / width;
        var widthEmu = targetWidthEmu;
        var heightEmu = Math.Min((long)(targetWidthEmu * ratio), 1_400_000L);

        // The part is declared as what the bytes actually are: a PNG declared as JPEG is a file Word
        // may refuse to open.
        var imagePart = main.AddImagePart(bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50
            ? ImagePartType.Png
            : ImagePartType.Jpeg);
        using (var imageStream = new MemoryStream(bytes))
        {
            imagePart.FeedData(imageStream);
        }

        var relationshipId = main.GetIdOfPart(imagePart);
        var element = Drawing(relationshipId, widthEmu, heightEmu);
        var paragraph = KeepWithNext(new Paragraph(new ParagraphProperties(new BiDi(), new Justification { Val = JustificationValues.Center })));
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

    private static Paragraph Paragraph(string text, int halfPoints, bool bold = false, bool light = false, bool center = false, bool grey = false)
    {
        // Bidi makes the paragraph read right to left; Start is then the right edge, the edge the
        // paragraph opens on, in Word and in LibreOffice alike.
        var properties = new ParagraphProperties(
            new BiDi(),
            new Justification { Val = center ? JustificationValues.Center : JustificationValues.Start });
        var paragraph = new Paragraph(properties);
        paragraph.AppendChild(TextRun(text, halfPoints, bold, light, grey));
        return paragraph;
    }

    /// <summary>Keeps this paragraph on the same page as the next one, so a card never breaks apart.</summary>
    private static Paragraph KeepWithNext(Paragraph paragraph)
    {
        paragraph.ParagraphProperties?.AppendChild(new KeepNext());
        return paragraph;
    }

    private static Run TextRun(string text, int halfPoints, bool bold = false, bool light = false, bool grey = false)
    {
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

        if (grey)
        {
            runProperties.AppendChild(new Color { Val = "63727F" });
        }

        run.AppendChild(runProperties);
        run.AppendChild(new Text(text) { Space = SpaceProcessingModeValues.Preserve });
        return run;
    }

    private static Paragraph PageBreak()
    {
        var run = new Run(new Break { Type = BreakValues.Page });
        return new Paragraph(new ParagraphProperties(new BiDi()), run);
    }

    private static SectionProperties SectionProperties() => new(
        new BiDi(),
        new PageSize { Width = 11906U, Height = 16838U, Orient = PageOrientationValues.Portrait },
        new PageMargin { Top = 720, Right = 720U, Bottom = 720, Left = 720U, Header = 360U, Footer = 360U, Gutter = 0U });
}
