using System.Text.Json;
using SanfBox.Application.Building;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The comparison that finally supplies `OfferValidation`'s <c>withdrawn</c> input: a row the previous reading carried and this one
/// does not. The three refusals matter more than the detection - a window that does not cover the row, a read that stopped early,
/// and a summary too old to know when its rows were published - because each of them would otherwise turn "we did not look" into
/// "it is gone", and the cost of that is a supplier's offer disappearing from a pack it still belongs in.
/// </summary>
public sealed class WithdrawnRowsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ARowTheNewReadNoLongerCarriesIsWithdrawn()
    {
        var previous = Document(days: 20, (6540, Now.AddDays(-2)), (6541, Now.AddDays(-3)), (6542, Now.AddDays(-4)));
        var current = Document(days: 20, (6540, Now.AddDays(-2)), (6541, Now.AddDays(-3)));

        var withdrawn = WithdrawnRows.Between(SummaryOf(previous), current);

        Assert.Equal([Link(previous, 6542)], withdrawn);
    }

    [Fact]
    public void ARowOutsideTheWindowReadNowIsNotWithdrawn()
    {
        // The previous reading covered forty days; this one covers twenty. The row from thirty days ago is absent from the new
        // read because nobody asked for it, and calling that a withdrawal would empty a supplier's older catalogue every time
        // somebody narrowed the window.
        var previous = Document(days: 40, (6540, Now.AddDays(-30)), (6541, Now.AddDays(-2)));
        var current = Document(days: 20, (6541, Now.AddDays(-2)));

        Assert.Empty(WithdrawnRows.Between(SummaryOf(previous), current));
    }

    [Fact]
    public void APartialReadWithdrawsNothing()
    {
        var previous = Document(days: 20, (6540, Now.AddDays(-2)), (6541, Now.AddDays(-3)));
        var current = Document(days: 20, (6540, Now.AddDays(-2))) with
        {
            Coverage = SourceNotice.Partial(SourceStopReason.PostCap, pages: 1, products: 1, pageCap: 20, detail: "a later page failed"),
        };

        Assert.Empty(WithdrawnRows.Between(SummaryOf(previous), current));
    }

    [Fact]
    public void ASummaryWhoseOwnReadRanOutWithdrawsNothing()
    {
        var previous = Document(days: 20, (6540, Now.AddDays(-2)), (6541, Now.AddDays(-3))) with
        {
            Coverage = SourceNotice.CappedPosts(pages: 3, posts: 20, pageCap: 20, postCap: 20),
        };
        var current = Document(days: 20, (6540, Now.AddDays(-2)));

        Assert.Empty(WithdrawnRows.Between(SummaryOf(previous), current));
    }

    [Fact]
    public void ASummaryFromBeforeTheRowsCarriedTheirDateWithdrawsNothing()
    {
        // The shape the cache holds for every pack built before this rule existed: rows, no date on them, no window on the
        // summary. It cannot answer the question, and an unanswerable question is not a yes.
        const string old = """
        {"quality":{"rows":1,"ready":0,"needsReview":1,"withoutName":0,"withoutPrice":0,"withoutSku":0,"withoutUnitsPerCarton":0,
        "allRows":[{"rowKey":"https://t.me/kidsworldstore/6542","position":1,"name":"اسكوتر","status":"NeedsReview","sentence":"x","reasons":[]}]}}
        """;

        var current = Document(days: 20, (6540, Now.AddDays(-2)));

        Assert.Empty(WithdrawnRows.Between(old, current));
    }

    [Fact]
    public void ASummaryThatCannotBeReadWithdrawsNothing()
    {
        var current = Document(days: 20, (6540, Now.AddDays(-2)));

        Assert.Empty(WithdrawnRows.Between("{not json", current));
        Assert.Empty(WithdrawnRows.Between(null, current));
        Assert.Empty(WithdrawnRows.Between("{\"supplier\":{\"title\":\"x\"}}", current));
    }

    [Fact]
    public void WithoutLeavesTheRowOutAndRecountsTheRows()
    {
        var document = Document(days: 20, (6540, Now.AddDays(-2)), (6541, Now.AddDays(-3)));
        var withdrawn = new HashSet<string>(StringComparer.Ordinal) { Link(document, 6541) };

        var kept = WithdrawnRows.Without(document, withdrawn);

        var only = Assert.Single(kept.Products);
        Assert.Equal(6540L, only.Post.Id);
        // The cover's number is recounted: a pack that promises two rows and carries one is a file a buyer can check and win.
        Assert.Equal(1, kept.Stats.Products);
    }

    /// <summary>One product per post, so a row key identifies one row - which is what a real build produces.</summary>
    private static SanfBoxDocument Document(int days, params (int Id, DateTimeOffset Published)[] posts)
    {
        Assert.True(ChannelHandle.TryCreate("kidsworldstore", out var handle, out _));

        var products = posts
            .Select((post, index) => new ProductEntry
            {
                Position = index + 1,
                Post = new ChannelPost(handle, post.Id, post.Published, "منتج", []),
                Name = "منتج " + post.Id,
                UnitPrice = new Money(100m, "EGP"),
                Status = DataStatus.Text,
            })
            .ToList();

        return new SanfBoxDocument(
            new SupplierIdentity(handle, "متجر", string.Empty, [], null, null),
            products,
            new PackStats { Products = products.Count, PostsRead = products.Count },
            ChannelPostWindow.LastDays(Now, days),
            Now,
            "EGP");
    }

    /// <summary>The summary as the pack store writes it, which is the shape the comparison reads.</summary>
    private static string SummaryOf(SanfBoxDocument document) =>
        JsonSerializer.Serialize(new { quality = QualitySummary.Of(document) });

    private static string Link(SanfBoxDocument document, int postId) =>
        QualityQueue.RowKeyOf(document.Products.Single(product => product.Post.Id == postId));
}
