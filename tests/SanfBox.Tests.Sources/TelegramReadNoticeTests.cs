using System.Net;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;
using SanfBox.Infrastructure.Telegram;

namespace SanfBox.Tests.Sources;

/// <summary>
/// What a channel read covered, over a stubbed t.me: the channel running out is complete, the post ceiling stopping it
/// is capped, and a page that fails after earlier ones leaves a partial read rather than a silent end. The page bodies
/// are the captured preview, so the parser is reading what t.me actually served.
/// </summary>
public sealed class TelegramReadNoticeTests
{
    private static string Fixture() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "kidsworldstore-preview.html"));

    /// <summary>A t.me that answers with the pages it was given, in order.</summary>
    private sealed class StubTelegram(params (HttpStatusCode Status, string Body)[] pages) : HttpMessageHandler
    {
        private int _index;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var page = pages[Math.Min(_index++, pages.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(page.Status) { Content = new StringContent(page.Body) });
        }
    }

    private static TelegramPublicPreviewSource Source(HttpMessageHandler handler)
    {
        var options = new TelegramOptions { MaxPages = 10, PageDelayMilliseconds = 0 };
        return new TelegramPublicPreviewSource(new HttpClient(handler), options);
    }

    private static ChannelHandle Handle() =>
        ChannelHandle.TryCreate("kidsworldstore", out var handle, out _) ? handle : throw new InvalidOperationException();

    [Fact]
    public async Task AChannelThatRunsOutIsComplete()
    {
        var source = Source(new StubTelegram((HttpStatusCode.OK, Fixture()), (HttpStatusCode.OK, "<html></html>")));
        var state = new ChannelReadState();
        var window = new ChannelPostWindow(DateTimeOffset.UtcNow.AddYears(-2), DateTimeOffset.UtcNow, 20000);

        var posts = new List<ChannelPost>();
        await foreach (var post in source.ReadPostsAsync(Handle(), window, state, TestContext.Current.CancellationToken))
        {
            posts.Add(post);
        }

        Assert.NotEmpty(posts);
        Assert.NotNull(state.Notice);
        Assert.Equal(SourceCompleteness.Complete, state.Notice!.Completeness);
        Assert.True(state.Notice.ClaimsFullHistory);
    }

    [Fact]
    public async Task AChannelStoppedByThePostCeilingSaysSo()
    {
        var source = Source(new StubTelegram((HttpStatusCode.OK, Fixture())));
        var state = new ChannelReadState();
        var window = new ChannelPostWindow(DateTimeOffset.UtcNow.AddYears(-2), DateTimeOffset.UtcNow, 2);

        var count = 0;
        await foreach (var post in source.ReadPostsAsync(Handle(), window, state, TestContext.Current.CancellationToken))
        {
            count++;
        }

        Assert.Equal(2, count);
        Assert.NotNull(state.Notice);
        Assert.Equal(SourceCompleteness.Capped, state.Notice!.Completeness);
        Assert.Equal(SourceStopReason.PostCap, state.Notice.StoppedBecause);
        Assert.False(state.Notice.ClaimsFullHistory);
        Assert.Contains("2", state.Notice.Sentence!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APageThatFailsAfterEarlierOnesLeavesAPartialReadAndSaysWhichPage()
    {
        var source = Source(new StubTelegram(
            (HttpStatusCode.OK, Fixture()),
            (HttpStatusCode.InternalServerError, "boom")));

        var state = new ChannelReadState();
        var window = new ChannelPostWindow(DateTimeOffset.UtcNow.AddYears(-2), DateTimeOffset.UtcNow, 20000);
        var posts = new List<ChannelPost>();

        await Assert.ThrowsAsync<SanfBox.Application.Ports.ChannelSourceException>(async () =>
        {
            await foreach (var post in source.ReadPostsAsync(Handle(), window, state, TestContext.Current.CancellationToken))
            {
                posts.Add(post);
            }
        });

        Assert.NotEmpty(posts);
        Assert.NotNull(state.Notice);
        Assert.Equal(SourceCompleteness.Partial, state.Notice!.Completeness);
        Assert.Equal(SourceStopReason.PageFailed, state.Notice.StoppedBecause);
        Assert.False(state.Notice.ClaimsFullHistory);
    }
}
