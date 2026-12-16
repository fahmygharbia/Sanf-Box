using SanfBox.Application.Building;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The pilot's quality report, counted from the pack that was built rather than from a sample chosen afterwards: how many
/// rows are ready, how many need a person, and for each row what is missing. The denominators are the point - a report
/// that quietly divides by the rows it liked is worse than no report.
/// </summary>
public sealed class PackQualityReportTests
{
    private static ProductEntry Row(int position, string? name, DataStatus status, decimal? unitPrice = 40m, string? sku = "S-1", int? units = 12) =>
        new()
        {
            Position = position,
            Post = new ChannelPost(Handle(), position, DateTimeOffset.UnixEpoch, name, []),
            Name = name,
            Sku = sku,
            UnitPrice = unitPrice is { } price ? new Money(price, "EGP") : null,
            UnitsPerCarton = units,
            Status = status,
        };

    private static SanfBoxDocument Document(params ProductEntry[] rows) =>
        new(
            new SupplierIdentity(Handle(), "متجر", "", [], null, null),
            rows,
            new PackStats(),
            ChannelPostWindow.LastDays(DateTimeOffset.UnixEpoch, 30, 100),
            DateTimeOffset.UnixEpoch,
            "EGP");

    [Fact]
    public void ACleanRowIsReadyAndSaysNothing()
    {
        var report = PackQualityReport.Of(Document(Row(1, "شامبو", DataStatus.ImageRead)));

        Assert.Equal(1, report.Rows);
        Assert.Equal(1, report.Ready);
        Assert.True(report.Rows_[0].Clean);
        Assert.Equal(1d, report.ReadyShare);
    }

    [Fact]
    public void ARowCanBeMissingTwoThingsAtOnceAndBothAreNamed()
    {
        var report = PackQualityReport.Of(Document(Row(1, null, DataStatus.NeedsReview, unitPrice: null)));

        Assert.Equal(0, report.Ready);
        Assert.Contains(RowProblem.NoName, report.Rows_[0].Problems);
        Assert.Contains(RowProblem.NoPrice, report.Rows_[0].Problems);
        Assert.Contains(RowProblem.NeedsReview, report.Rows_[0].Problems);
        Assert.Equal(1, report.WithoutName);
        Assert.Equal(1, report.WithoutPrice);
        Assert.Equal(1, report.NeedsReview);
    }

    [Fact]
    public void TheDenominatorIsEveryRowInThePack()
    {
        var report = PackQualityReport.Of(Document(
            Row(1, "شامبو", DataStatus.ImageRead),
            Row(2, null, DataStatus.NeedsReview),
            Row(3, "بلسم", DataStatus.ImageRead),
            Row(4, "كريم", DataStatus.Text)));

        Assert.Equal(4, report.Rows);
        Assert.Equal(2, report.Ready);
        Assert.Equal(0.5d, report.ReadyShare);

        // A row read from the text alone is not clean either: nothing looked at its picture.
        Assert.Contains(RowProblem.TextOnly, report.Rows_[3].Problems);
    }

    [Fact]
    public void AnEmptyPackIsZeroAndNotAPerfectScore()
    {
        var report = PackQualityReport.Of(Document());

        Assert.Equal(0, report.Rows);
        Assert.Equal(0d, report.ReadyShare);
    }

    [Fact]
    public void TheLinesSayTheShareLastAndNameWhatIsMissing()
    {
        var lines = PackQualityReport.Of(Document(Row(1, null, DataStatus.NeedsReview, unitPrice: null))).Lines();

        Assert.Contains(lines, line => line.Contains("الصفوف: 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("من غير اسم: 1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("من غير سعر: 1", StringComparison.Ordinal));
    }

    private static ChannelHandle Handle() => ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();
}
