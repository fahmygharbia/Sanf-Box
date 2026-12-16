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
            // A row read from a picture rather than from the text alone: "text only" is itself a reason to review, so a
            // row built as text would never be the clean row this file needs to compare against.
            Status = DataStatus.ImageRead,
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

    /// <summary>
    /// The summary is what a screen reads, so this is where an approval has to show up: a queue that says nothing was
    /// decided while a decision exists tells a person the opposite of the truth.
    /// </summary>
    [Fact]
    public void ASummaryCarriesTheDecisionsThatExist()
    {
        var pack = Pack(Row(1, null));
        var key = QualityQueue.RowKeyOf(pack.Products[0]);
        var ledger = new OperatorLedger()
            .Record(new OperatorAction(key, OperatorActionKind.Approve, "fahmy", At, "اتأكدت منه"));

        var summary = QualitySummary.Of(pack, OperatorLookup.From(ledger));

        Assert.True(summary.HistoryKnown);
        var row = Assert.Single(summary.Queue);
        Assert.True(row.Approved);
        Assert.False(row.Suppressed);
    }

    /// <summary>
    /// A history that cannot be read is unknown, not empty. This is the fail-closed rule the spend ceiling uses, applied
    /// to the queue: an unread decision must never be presented as no decision.
    /// </summary>
    [Fact]
    public async Task AHistoryThatCannotBeReadIsUnknownRatherThanNone()
    {
        var pack = Pack(Row(1, null));

        var lookup = await OperatorHistory.ReadAsync(new ThrowingLedger(), TestContext.Current.CancellationToken);
        var summary = QualitySummary.Of(pack, lookup);

        Assert.False(lookup.Known);
        Assert.False(summary.HistoryKnown);
        var row = Assert.Single(summary.Queue);
        Assert.Null(row.Approved);
        Assert.Null(row.Suppressed);
        Assert.Null(row.Corrections);
        // The row is still queued for its own reasons: an unread history does not hide the row, it only refuses to
        // claim anything about what was decided.
        Assert.Equal("NeedsReview", row.Status);
    }

    /// <summary>
    /// The wiring, not just the type: what the API actually serializes for a built pack has to carry the decision.
    /// </summary>
    [Fact]
    public void TheBuiltPacksSummaryCarriesTheDecision()
    {
        var pack = Pack(Row(1, null));
        var key = QualityQueue.RowKeyOf(pack.Products[0]);
        var ledger = new OperatorLedger()
            .Record(new OperatorAction(key, OperatorActionKind.Approve, "fahmy", At, "اتأكدت منه"));

        var summary = new SanfBox.Api.PackStore().Summary("pack-1", new BuildPackResult(pack, new Dictionary<string, byte[]>()), OperatorLookup.From(ledger));
        var json = System.Text.Json.JsonSerializer.Serialize(summary);

        // The summary is serialized without a naming policy on the path that stores it: the anonymous member keeps its
        // own name ("quality") while the record it carries uses its declared property names. That mix is why the reader
        // that serves the queue looks every key up ignoring case.
        var node = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        var quality = node["quality"]!.AsObject();
        Assert.True(quality["HistoryKnown"]!.GetValue<bool>());
        var row = quality["Queue"]!.AsArray()[0]!.AsObject();
        Assert.True(row["Approved"]!.GetValue<bool>());
        Assert.Equal(key, row["RowKey"]!.GetValue<string>());
    }

    private sealed class ThrowingLedger : SanfBox.Application.Building.IOperatorLedgerStore
    {
        public Task<IReadOnlyList<OperatorAction>> HistoryAsync(string rowKey, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the store is down");

        public Task<OperatorLedger> LedgerAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the store is down");

        public Task AppendAsync(OperatorAction action, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the store is down");
    }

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

        var queue = QualityQueue.Of(pack, OperatorLookup.From(ledger));

        Assert.Single(queue);
        Assert.Equal(ValidationStatus.Rejected, queue[0].Validation.Status);
        Assert.True(queue[0].Operator!.Suppressed);
        Assert.True(queue[0].HistoryKnown);
    }
}
