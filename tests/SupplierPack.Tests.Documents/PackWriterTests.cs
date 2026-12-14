using System.Text;
using DocumentFormat.OpenXml.Packaging;
using SupplierPack.Application.Ports;
using SupplierPack.Documents;

namespace SupplierPack.Tests.Documents;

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
    public void TheLegendExplainsTheEmDash()
    {
        Assert.Contains("«—»", PackText.Legend(), StringComparison.Ordinal);
        Assert.Contains("يحتاج مراجعة", PackText.Legend(), StringComparison.Ordinal);
    }

    [Fact]
    public void PriceFormattingKeepsTheCurrencyWithTheNumber()
    {
        Assert.Equal("1000 جنيه مصري", PackText.Price(new SupplierPack.Domain.Catalogue.Money(1000m, "EGP")).Replace("\u200E", string.Empty, StringComparison.Ordinal));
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
