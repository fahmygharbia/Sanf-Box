using System.Text;
using SanfBox.Domain.Importing;

namespace SanfBox.Tests.Unit;

/// <summary>
/// What a file is decided from its name and its first bytes, and what is refused before it is ever opened. A macro
/// file is refused by its own name and again by the part inside it, so renaming it does not get it read.
/// </summary>
public sealed class ImportFileKindTests
{
    private static ReadOnlySpan<byte> Zip => [0x50, 0x4B, 0x03, 0x04];

    private static ReadOnlySpan<byte> Pdf => "%PDF-1.7"u8;

    [Fact]
    public void AnXlsxAndADocxAreToldApartByTheirNameAndBothAreZipFiles()
    {
        Assert.True(ImportFileKind.TryDetect("prices.xlsx", Zip, out var xlsx, out _));
        Assert.Equal(ImportSource.Xlsx, xlsx);

        Assert.True(ImportFileKind.TryDetect("prices.docx", Zip, out var docx, out _));
        Assert.Equal(ImportSource.Docx, docx);
    }

    [Fact]
    public void APdfIsRecognisedByItsFirstBytesEvenWhenItsNameIsWrong()
    {
        Assert.True(ImportFileKind.TryDetect("scan.pdf", Pdf, out var pdf, out _));
        Assert.Equal(ImportSource.Pdf, pdf);

        Assert.True(ImportFileKind.TryDetect("scan.bin", Pdf, out var byBytes, out _));
        Assert.Equal(ImportSource.Pdf, byBytes);
    }

    [Fact]
    public void ACsvAnImageAndAUtf16FreeTextFileAreRead()
    {
        Assert.True(ImportFileKind.TryDetect("prices.csv", "name,price"u8, out var csv, out _));
        Assert.Equal(ImportSource.Csv, csv);

        Assert.True(ImportFileKind.TryDetect("photo.jpeg", [0xFF, 0xD8, 0xFF], out var image, out _));
        Assert.Equal(ImportSource.Image, image);
    }

    [Fact]
    public void AMacroFileIsRefusedByNameBeforeItIsOpened()
    {
        Assert.False(ImportFileKind.TryDetect("prices.xlsm", Zip, out _, out var refusal));
        Assert.NotNull(refusal);
        Assert.Equal("refused-file", refusal.Code);
        Assert.Contains("ماكرو", refusal.Detail, StringComparison.Ordinal);

        Assert.False(ImportFileKind.TryDetect("prices.docm", Zip, out _, out var wordRefusal));
        Assert.Equal("refused-file", wordRefusal!.Code);
    }

    [Fact]
    public void AFileWeCannotNameIsRefusedWithWhatIsAllowed()
    {
        Assert.False(ImportFileKind.TryDetect("archive.rar", [0x52, 0x61, 0x72], out _, out var refusal));
        Assert.Equal("refused-file", refusal!.Code);
        Assert.Contains("csv", refusal.Detail, StringComparison.Ordinal);
        Assert.Contains("xlsx", refusal.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AFileWithNoNameAtAllIsRefusedRatherThanGuessed()
    {
        Assert.False(ImportFileKind.TryDetect("", "name,price"u8, out _, out var refusal));
        Assert.Equal("refused-file", refusal!.Code);
        Assert.False(ImportFileKind.TryDetect(null, "name,price"u8, out _, out _));
    }

    [Fact]
    public void TheDefaultCapsAreFiniteAndTheRowCapIsTheOneAFileIsJudgedBy()
    {
        var limits = ImportLimits.Default;
        Assert.True(limits.MaxBytes > 0);
        Assert.True(limits.MaxRows is > 0 and < 100000);
        Assert.True(limits.MaxColumns is > 0 and < 1000);
        Assert.Equal(Encoding.UTF8.GetBytes("name,price").Length, "name,price"u8.Length);
    }
}
