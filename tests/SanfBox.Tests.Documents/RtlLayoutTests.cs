using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Documents;

/// <summary>
/// The pack is written right to left, and that has to be visible in the file itself, not only in the
/// words: every paragraph carries bidi, every table reads its columns from the right, and the header
/// band keeps the reading order of its runs. The geometry of the rendered pages is checked separately
/// by tools/verify_rtl.py, which reads the coordinates back out of the PDF.
/// </summary>
public sealed class RtlLayoutTests
{
    private static readonly Dictionary<string, byte[]> NoPictures = new(StringComparer.Ordinal);

    private static async Task<Body> DocxBody()
    {
        var bytes = await new PackWriter().WriteAsync(PackFixture.Document(), NoPictures, PackFormat.Docx, TestContext.Current.CancellationToken);
        var package = WordprocessingDocument.Open(new MemoryStream(bytes), false);
        return package.MainDocumentPart!.Document!.Body!;
    }

    [Fact]
    public async Task EveryParagraphDeclaresRightToLeft()
    {
        var body = await DocxBody();
        var paragraphs = body.Descendants<Paragraph>().ToList();

        Assert.NotEmpty(paragraphs);
        var withoutBidi = paragraphs.Where(paragraph => paragraph.ParagraphProperties?.BiDi is null).ToList();
        Assert.True(withoutBidi.Count == 0, $"{withoutBidi.Count} of {paragraphs.Count} paragraphs do not declare right to left");
    }

    [Fact]
    public async Task EveryTableReadsItsColumnsFromTheRight()
    {
        var body = await DocxBody();
        var tables = body.Descendants<Table>().ToList();

        Assert.NotEmpty(tables);
        Assert.All(tables, table => Assert.NotNull(table.GetFirstChild<TableProperties>()?.BiDiVisual));
    }

    [Fact]
    public async Task TheSectionDeclaresRightToLeft()
    {
        var body = await DocxBody();

        Assert.NotNull(body.GetFirstChild<SectionProperties>()?.GetFirstChild<BiDi>());
    }

    [Fact]
    public async Task TheHeaderBandKeepsItsReadingOrder()
    {
        var body = await DocxBody();

        // The card header is the paragraph that opens with the row number: number, then name, then status.
        var header = body.Descendants<Paragraph>()
            .First(paragraph => paragraph.InnerText.StartsWith("١ ", StringComparison.Ordinal));
        var runs = header.Descendants<Run>().Select(run => run.InnerText).ToList();

        Assert.Equal(3, runs.Count);
        Assert.StartsWith("١", runs[0], StringComparison.Ordinal);
        Assert.Contains("اسكوتر", runs[1], StringComparison.Ordinal);
        Assert.Contains("نص", runs[2], StringComparison.Ordinal);
        Assert.Equal(JustificationValues.Start, header.ParagraphProperties!.Justification!.Val!.Value);
    }

    [Fact]
    public void APriceIsWrittenWithoutALeftToRightMarker()
    {
        // An LRM in front of the amount makes the browser and the PDF read the line left to right.
        var price = PackText.Price(new SanfBox.Domain.Catalogue.Money(1000m, "EGP"));

        Assert.DoesNotContain('\u200E', price);
        Assert.StartsWith("١٠٠٠", price, StringComparison.Ordinal);
        Assert.EndsWith("جنيه مصري", price, StringComparison.Ordinal);
    }
}
