using SanfBox.Application.Building;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The exception queue is derived from the pack and the operator history, so these tests are about the two rules that
/// make it usable: only rows with something wrong are listed, and a row's key survives a rebuild so a decision made
/// once is still about that row the next time the source is built.
/// </summary>
public sealed class QualityQueueTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 16, 22, 0, 0, TimeSpan.Zero);

    private static ProductEntry Row(int position, string? name, string? permalink = null) =>
        new()
        {
            Position = position,
            Post = new ChannelPost(
                ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException(),
                position,
                At,
                name,
                []),
            Name = name,
            Sku = "FJ-6530",
            UnitsPerCarton = 12,
            UnitPrice = new Money(240m, "EGP"),
            Status = DataStatus.Text,
            PermalinkOverride = permalink,
        };

    private static SanfBoxDocument Pack(params ProductEntry[] rows) =>
        new(
            new SupplierIdentity(ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException(), "متجر", "", [], null, null),
            rows,
            new PackStats { PostsRead = rows.Length, PostsWithText = rows.Length, Products = rows.Length },
            ChannelPostWindow.LastDays(At, 30, 40),
            At,
            "EGP");

    [Fact]
    public void OnlyRowsWithSomethingWrongAreQueued()
    {
        var pack = Pack(Row(1, "شامبو بزيت الارجان"), Row(2, null), Row(3, "بلسم بالبروتين"));

        var queue = QualityQueue.Of(pack);

        Assert.Single(queue);
        Assert.Equal(2, queue[0].Position);
        Assert.Equal(ValidationStatus.NeedsReview, queue[0].Validation.Status);
        Assert.Contains(RowProblem.NoName, queue[0].Validation.Reasons);
    }

    [Fact]
    public void ARowsKeyIsTheLinkSoADecisionSurvivesARebuild()
    {
        var first = Pack(Row(1, null));
        var rebuilt = Pack(Row(1, null));

        Assert.Equal(QualityQueue.RowKeyOf(first.Products[0]), QualityQueue.RowKeyOf(rebuilt.Products[0]));
    }

    [Fact]
    public void ASuppressedRowIsQueuedAsRejectedRatherThanDisappearing()
    {
        var pack = Pack(Row(1, null));
        var key = QualityQueue.RowKeyOf(pack.Products[0]);
        var ledger = new OperatorLedger().Record(new OperatorAction(key, OperatorActionKind.Suppress, "fahmy", At, "مكرر"));

        var queue = QualityQueue.Of(pack, ledger);

        Assert.Single(queue);
        Assert.Equal(ValidationStatus.Rejected, queue[0].Validation.Status);
        Assert.True(queue[0].Operator.Suppressed);
    }
}
