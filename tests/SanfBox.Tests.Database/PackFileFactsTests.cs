using SanfBox.Api;
using SanfBox.Application.Ports;

namespace SanfBox.Tests.Database;

/// <summary>
/// Every format a pack can be written in has a name and a content type, and no two of them share one. This is the check that
/// fails when a format is added and the wire facts are forgotten - the shape of the defect that made the store branch on
/// <c>format == PackFormat.Pdf</c> in four places: a third format was served as a Word file with a workbook's bytes.
/// </summary>
public sealed class PackFileFactsTests
{
    public static TheoryData<PackFormat> Formats()
    {
        var data = new TheoryData<PackFormat>();
        foreach (var format in Enum.GetValues<PackFormat>())
        {
            data.Add(format);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public void EveryFormatHasAnExtensionAndAContentType(PackFormat format)
    {
        Assert.False(string.IsNullOrWhiteSpace(PackFileFacts.Extension(format)));
        Assert.True(PackFileFacts.ContentType(format).Contains('/', StringComparison.Ordinal));
    }

    [Fact]
    public void NoTwoFormatsShareAnExtensionOrAContentType()
    {
        var formats = Enum.GetValues<PackFormat>();

        Assert.Equal(formats.Length, formats.Select(PackFileFacts.Extension).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(formats.Length, formats.Select(PackFileFacts.ContentType).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void TheWorkbookIsASpreadsheetAndNotAWordFile()
    {
        Assert.Equal("xlsx", PackFileFacts.Extension(PackFormat.Xlsx));
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            PackFileFacts.ContentType(PackFormat.Xlsx));
    }
}
