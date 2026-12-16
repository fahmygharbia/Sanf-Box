using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A pack must not present what it did not read as though it read everything. Two facts reach a buyer through one
/// line: how much of the source was read, and how many pictures were left out because a request carries a bounded
/// number. The second is the one this test was written for - it was dropped in silence before.
/// </summary>
public sealed class PackCoverageTextTests
{
    private static SanfBoxDocument Document(int picturesNotRead, SourceNotice? coverage = null) =>
        new(
            new SupplierIdentity(
                ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException(),
                "متجر",
                "",
                [],
                null,
                null),
            [],
            new PackStats(),
            ChannelPostWindow.LastDays(DateTimeOffset.UnixEpoch, 30, 100),
            DateTimeOffset.UnixEpoch,
            "EGP")
        {
            Coverage = coverage,
            PicturesNotRead = picturesNotRead,
        };

    [Fact]
    public void APackThatLeftPicturesOutSaysHowMany()
    {
        var line = PackText.Coverage(Document(picturesNotRead: 3));

        Assert.Contains("3", line, StringComparison.Ordinal);
        Assert.Contains("متقرتش", line, StringComparison.Ordinal);
    }

    [Fact]
    public void APackThatReadEverythingSaysNothingAboutPictures()
    {
        Assert.Equal(string.Empty, PackText.Coverage(Document(picturesNotRead: 0)));
    }

    [Fact]
    public void ThePicturesLineJoinsTheSourcesOwnCoverageLineInsteadOfReplacingIt()
    {
        var coverage = SourceNotice.CappedPosts(pages: 2, posts: 40, pageCap: 400, postCap: 40);
        var line = PackText.Coverage(Document(picturesNotRead: 12, coverage));

        Assert.Contains(coverage.Sentence!, line, StringComparison.Ordinal);
        Assert.Contains("12", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "صورة واحدة")]
    [InlineData(2, "صورتين")]
    [InlineData(5, "5 صور")]
    [InlineData(11, "11 صورة")]
    public void TheCountIsWrittenTheWayArabicCounts(int pictures, string expected)
    {
        Assert.Contains(expected, PackText.Coverage(Document(pictures)), StringComparison.Ordinal);
    }
}
