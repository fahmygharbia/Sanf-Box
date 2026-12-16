using SanfBox.Application.Building;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The exception queue is derived from what each pack was built with plus the decisions of the moment it is asked for.
/// These tests are about the three things that make it usable: only rows with something wrong (or a decision on them)
/// are listed, a row's key survives a rebuild so a decision still applies, and the page never presents an incomplete or
/// unknown answer as a complete one.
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
            // row built as text would never be the clean row these tests compare against.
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

    /// <summary>One cached pack as the route sees it: its id, its source, when it was built, and the summary it stored.</summary>
    private static (string, string?, DateTimeOffset, string?) Cached(SanfBoxDocument pack, string id = "pack-1") =>
        (id, "jokergomla", At, System.Text.Json.JsonSerializer.Serialize(new { quality = QualitySummary.Of(pack) }));

    [Fact]
    public void OnlyRowsWithSomethingWrongAreQueued()
    {
        var pack = Pack(Row(1, "شامبو بزيت الارجان"), Row(2, null), Row(3, "بلسم بالبروتين"));

        var page = QualityQueuePage.Of([Cached(pack)], OperatorLookup.From(new OperatorLedger()));

        var row = Assert.Single(page.Rows);
        Assert.Equal(2, row.Position);
        Assert.Equal("NeedsReview", row.Status);
        Assert.Contains(nameof(RowProblem.NoName), row.Reasons);
        Assert.True(page.HistoryKnown);
        Assert.False(page.Truncated);
        Assert.Equal(0, page.UnreadablePacks);
    }

    [Fact]
    public void ARowsKeyIsTheLinkSoADecisionSurvivesARebuild()
    {
        var first = Pack(Row(1, null));
        var rebuilt = Pack(Row(1, null));

        Assert.Equal(QualityQueue.RowKeyOf(first.Products[0]), QualityQueue.RowKeyOf(rebuilt.Products[0]));
    }

    /// <summary>
    /// The case that made the queue derive at read time: the row was clean when the pack was built, and somebody
    /// suppressed it afterwards. A queue assembled at build time could never show this row.
    /// </summary>
    [Fact]
    public void ACleanRowSuppressedAfterTheBuildAppearsAsRejected()
    {
        var pack = Pack(Row(1, "شامبو بزيت الارجان"));
        var cached = Cached(pack);
        var key = QualityQueue.RowKeyOf(pack.Products[0]);

        // Nothing is queued before the decision exists.
        Assert.Empty(QualityQueuePage.Of([cached], OperatorLookup.From(new OperatorLedger())).Rows);

        var ledger = new OperatorLedger().Record(new OperatorAction(key, OperatorActionKind.Suppress, "fahmy", At, "مكرر"));

        var page = QualityQueuePage.Of([cached], OperatorLookup.From(ledger));

        var row = Assert.Single(page.Rows);
        Assert.Equal(key, row.RowKey);
        Assert.Equal("Rejected", row.Status);
        Assert.True(row.Suppressed);
    }

    /// <summary>
    /// A history that cannot be read is unknown, not empty. Every row still appears, with its decision unknown, because
    /// any of them could be a row somebody suppressed and hiding them would show a clear queue that is not clear.
    /// </summary>
    [Fact]
    public async Task AHistoryThatCannotBeReadIsUnknownAndHidesNothing()
    {
        var pack = Pack(Row(1, "شامبو بزيت الارجانت"), Row(2, null));

        var lookup = await OperatorHistory.ReadAsync(new ThrowingLedger(), TestContext.Current.CancellationToken);
        var page = QualityQueuePage.Of([Cached(pack)], lookup);

        Assert.False(lookup.Known);
        Assert.False(page.HistoryKnown);
        // Both rows: the clean one too, because we cannot know whether a decision was made about it.
        Assert.Equal(2, page.Rows.Count);
        Assert.All(page.Rows, row =>
        {
            Assert.Null(row.Approved);
            Assert.Null(row.Suppressed);
            Assert.Null(row.Corrections);
        });
        // The nameless row is still queued for its own reason, not because the history was unread.
        Assert.Contains(page.Rows, row => row.Reasons.Contains(nameof(RowProblem.NoName)));
    }

    [Fact]
    public void APackThatCannotBeReadIsCountedRatherThanSkipped()
    {
        var good = Cached(Pack(Row(1, null)), "pack-good");

        var page = QualityQueuePage.Of(
            [
                good,
                ("pack-blank", "shop", At, null),
                ("pack-broken", "shop", At, "{not json"),
                ("pack-old", "shop", At, "{\"quality\":{\"rows\":2}}"),
            ],
            OperatorLookup.From(new OperatorLedger()));

        Assert.Equal(3, page.UnreadablePacks);
        Assert.Single(page.Rows);
    }

    /// <summary>
    /// A structurally valid summary with one malformed row: the pack is unreadable rather than half-read. Returning the
    /// rows that parsed would show a partial queue with nothing in the response saying a row was dropped.
    /// </summary>
    [Fact]
    public void APackWithOneMalformedRowIsUnreadableRatherThanHalfRead()
    {
        var summary = "{\"quality\":{\"allRows\":["
            + "{\"rowKey\":\"https://t.me/jokergomla/1\",\"position\":1,\"name\":\"شامبو\",\"status\":\"NeedsReview\",\"sentence\":\"\",\"reasons\":[\"NoPrice\"]},"
            + "{\"position\":2,\"name\":\"بلسم\",\"status\":\"NeedsReview\"}"
            + "]}}";

        var page = QualityQueuePage.Of(
            [("pack-1", "shop", At, summary)],
            OperatorLookup.From(new OperatorLedger()));

        Assert.Equal(1, page.UnreadablePacks);
        Assert.Empty(page.Rows);
    }

    [Fact]
    public void AListThatReachedTheLimitSaysItIsTruncated()
    {
        var pack = Pack([.. Enumerable.Range(1, 5).Select(position => Row(position, null))]);

        var page = QualityQueuePage.Of([Cached(pack)], OperatorLookup.From(new OperatorLedger()), limit: 2);

        Assert.Equal(2, page.Rows.Count);
        Assert.True(page.Truncated);

        var full = QualityQueuePage.Of([Cached(pack)], OperatorLookup.From(new OperatorLedger()));
        Assert.Equal(5, full.Rows.Count);
        Assert.False(full.Truncated);
    }

    /// <summary>
    /// The wiring: what the API stores for a built pack carries every row's facts, clean rows included, because the queue
    /// is derived from those facts later.
    /// </summary>
    [Fact]
    public void TheBuiltPacksSummaryCarriesEveryRowsFacts()
    {
        var pack = Pack(Row(1, "شامبو بزيت الارجان"), Row(2, null));

        var summary = new SanfBox.Api.PackStore().Summary("pack-1", new BuildPackResult(pack, new Dictionary<string, byte[]>()));
        var json = System.Text.Json.JsonSerializer.Serialize(summary);

        // The summary is serialized without a naming policy on the path that stores it: the anonymous member keeps its
        // own name ("quality") while the record it carries uses its declared property names. That mix is why the reader
        // that serves the queue looks every key up ignoring case.
        var quality = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject()["quality"]!.AsObject();
        var rows = quality["AllRows"]!.AsArray();

        Assert.Equal(2, rows.Count);
        Assert.Equal("Valid", rows[0]!["Status"]!.GetValue<string>());
        Assert.Equal("NeedsReview", rows[1]!["Status"]!.GetValue<string>());
        Assert.Equal(QualityQueue.RowKeyOf(pack.Products[0]), rows[0]!["RowKey"]!.GetValue<string>());
    }

    private sealed class ThrowingLedger : IOperatorLedgerStore
    {
        public Task<IReadOnlyList<OperatorAction>> HistoryAsync(string rowKey, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the store is down");

        public Task<OperatorLedger> LedgerAsync(CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the store is down");

        public Task AppendAsync(OperatorAction action, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the store is down");
    }
}
