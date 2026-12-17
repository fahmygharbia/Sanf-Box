using System.Text;
using DocumentFormat.OpenXml.Packaging;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Documents;

public sealed class PackWriterTests
{
    private static readonly Dictionary<string, byte[]> NoPictures = new(StringComparer.Ordinal);

    [Fact]
    public async Task WritesADocxThatWordCanOpen()
    {
        var bytes = await new PackWriter().WriteAsync(PackFixture.Document(), NoPictures, PackFormat.Docx, CancellationToken.None);

        Assert.NotEmpty(bytes);
        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);

        using var stream = new MemoryStream(bytes);
        using var package = WordprocessingDocument.Open(stream, false);
        var body = package.MainDocumentPart?.Document?.Body;
        Assert.NotNull(body);
        var text = body!.InnerText;
        Assert.Contains("Sanf Box", text, StringComparison.Ordinal);
        Assert.Contains("اسكوتر للاطفال", text, StringComparison.Ordinal);
        Assert.Contains("1000", text, StringComparison.Ordinal);
        Assert.Contains("—", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WritesAPdfWithTheArabicFontEmbedded()
    {
        var bytes = await new PackWriter().WriteAsync(PackFixture.Document(), NoPictures, PackFormat.Pdf, CancellationToken.None);

        Assert.NotEmpty(bytes);
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.True(bytes.Length > 8000, "A PDF with an embedded Arabic font is never this small.");
    }

    [Fact]
    public async Task ADocxFromACappedReadPrintsHowMuchWasRead()
    {
        var capped = PackFixture.Document() with
        {
            Coverage = SanfBox.Domain.Sources.SourceNotice.Capped(
                SanfBox.Domain.Sources.SourceStopReason.PageCap,
                pages: 3,
                products: 700,
                pageCap: 3),
        };

        var bytes = await new PackWriter().WriteAsync(capped, NoPictures, PackFormat.Docx, CancellationToken.None);

        using var stream = new MemoryStream(bytes);
        using var package = WordprocessingDocument.Open(stream, false);
        var text = package.MainDocumentPart?.Document?.Body?.InnerText ?? string.Empty;

        Assert.Contains("700", text, StringComparison.Ordinal);
        Assert.Contains("3", text, StringComparison.Ordinal);
        Assert.False(capped.Coverage!.ClaimsFullHistory);
    }

    [Fact]
    public async Task ADocxFromAWholeReadSaysNothingAboutCoverage()
    {
        var whole = PackFixture.Document() with
        {
            Coverage = SanfBox.Domain.Sources.SourceNotice.Complete(2, 40, 400),
        };

        Assert.Equal(string.Empty, PackText.Coverage(whole));

        var bytes = await new PackWriter().WriteAsync(whole, NoPictures, PackFormat.Docx, CancellationToken.None);
        using var stream = new MemoryStream(bytes);
        using var package = WordprocessingDocument.Open(stream, false);
        var text = package.MainDocumentPart?.Document?.Body?.InnerText ?? string.Empty;

        Assert.DoesNotContain("وقفنا عند", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLegendExplainsTheEmDash()
    {
        Assert.Contains("«—»", PackText.Legend(), StringComparison.Ordinal);
        Assert.Contains("يحتاج مراجعة", PackText.Legend(), StringComparison.Ordinal);
    }

    [Fact]
    public void PriceFormattingKeepsTheCurrencyWithTheNumber()
    {
        Assert.Equal("1000 جنيه مصري", PackText.Price(new SanfBox.Domain.Catalogue.Money(1000m, "EGP")).Replace("\u200E", string.Empty, StringComparison.Ordinal));
        Assert.Equal("ريال سعودي", PackText.CurrencyWord("SAR"));
    }

    [Fact]
    public void EveryContactCarriesWhereItShouldOpen()
    {
        var supplier = PackFixture.Document().Supplier;
        var links = PackText.ContactLinks(supplier);

        Assert.Contains(links, link => link.Url == "tel:+201278706667");
        Assert.Contains(links, link => link.Url == "https://t.me/kidsworldstore");
    }
}

/// <summary>
/// A picture the writers cannot decode is a real thing: a photo link that answered with an HTML error
/// page, a truncated download, a format the decoder does not know. It must cost that one picture, not
/// the whole file — the file is made at download time, so a throw here is a download that never happens.
/// </summary>
public sealed class PackWriterWithABrokenPictureTests
{
    private static readonly byte[] NotAPicture = "<html>404 not found</html>"u8.ToArray();

    private static SanfBoxDocument DocumentWithOnePicture() =>
        PackFixture.Document() with
        {
            Products =
            [
                PackFixture.Document().Products[0] with { ImageUrl = "https://example.test/photo.jpg" },
            ],
        };

    [Fact]
    public async Task ThePdfIsStillWritten()
    {
        var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["https://example.test/photo.jpg"] = NotAPicture };

        var bytes = await new PackWriter().WriteAsync(DocumentWithOnePicture(), pictures, PackFormat.Pdf, CancellationToken.None);

        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
    }

    [Fact]
    public async Task TheDocxIsStillWritten()
    {
        var pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["https://example.test/photo.jpg"] = NotAPicture };

        var bytes = await new PackWriter().WriteAsync(DocumentWithOnePicture(), pictures, PackFormat.Docx, CancellationToken.None);

        Assert.Equal((byte)'P', bytes[0]);
        Assert.Equal((byte)'K', bytes[1]);
    }
}

/// <summary>
/// The exported file is the customer's copy, so it carries no implementation words. This writes the real document and
/// reads the text back out of it: a screen or a cover that mentions the engine is exactly what the requirement forbids.
/// </summary>
public sealed class TheExportedFileSaysNothingAboutHowItWasBuilt
{
    private static readonly string[] Technical = ["OCR", "موديل", "حصة", "Tesseract", "الموديل", "provider", "engine"];

    [Fact]
    public async Task TheDocxCoverAndLegendCarryNoEngineWords()
    {
        var bytes = await new PackWriter().WriteAsync(PackFixture.Document(), new Dictionary<string, byte[]>(StringComparer.Ordinal), PackFormat.Docx, CancellationToken.None);

        using var archive = new System.IO.Compression.ZipArchive(new MemoryStream(bytes), System.IO.Compression.ZipArchiveMode.Read);
        var entry = archive.GetEntry("word/document.xml");
        Assert.NotNull(entry);
        using var reader = new StreamReader(entry!.Open());
        var text = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);

        // The document was really read: without this the absence checks below would pass on an empty string.
        Assert.Contains("يعني المنصة", text, StringComparison.Ordinal);

        foreach (var word in Technical)
        {
            Assert.DoesNotContain(word, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ThePdfLegendCarriesNoEngineWords()
    {
        var bytes = await new PackWriter().WriteAsync(PackFixture.Document(), new Dictionary<string, byte[]>(StringComparer.Ordinal), PackFormat.Pdf, CancellationToken.None);

        // The PDF's own text is compressed, so this checks the strings the writer feeds it rather than the bytes: the
        // legend is the only customer-facing prose it emits, and it must not name the engine.
        Assert.NotEmpty(bytes);
        foreach (var word in Technical)
        {
            Assert.DoesNotContain(word, PackText.Legend(), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(word, PackText.OrderLegend(), StringComparison.OrdinalIgnoreCase);
        }
    }
}

/// <summary>A pack with no mode recorded still writes, because the cover no longer carries a mode line at all.</summary>
public sealed class PackWithoutAModeTests
{
    [Fact]
    public async Task ADocumentWithNoModeStillWrites()
    {
        var bytes = await new PackWriter().WriteAsync(PackFixture.Document(), new Dictionary<string, byte[]>(StringComparer.Ordinal), PackFormat.Docx, CancellationToken.None);

        Assert.NotEmpty(bytes);
    }
}
