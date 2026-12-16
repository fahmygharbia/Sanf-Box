using System.Text.Json.Nodes;
using SanfBox.Application.Ports;
using SanfBox.Application.Refresh;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Sources;

/// <summary>
/// What a cached reading holds: the source's own posts, its own text and pictures, and the coverage of the read. Nothing
/// here interprets the posts - building rows from them is a separate step, so a cached reading survives a change in the
/// building rules.
/// </summary>
public sealed class ChannelReadingTests
{
    private static ChannelHandle Handle() =>
        ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();

    private static ChannelPost Post(long id, string? text, int photos = 0) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), text,
            [.. Enumerable.Range(0, photos).Select(index => new PostMedia(MediaKind.Photo, $"https://cdn/{id}/{index}.jpg", index))]);

    private sealed class Stub(IReadOnlyList<ChannelPost> posts, SourceNotice? notice) : IChannelSource
    {
        public string Name => "stub";

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(handle, "متجر", "", [], null, null)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            ChannelReadState state,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            state.Notice = notice;
            foreach (var post in posts)
            {
                yield return post;
                await Task.Yield();
            }
        }
    }

    private static async Task<JsonNode> Read(IReadOnlyList<ChannelPost> posts, SourceNotice? notice = null)
    {
        var reading = new ChannelReading(new Stub(posts, notice));
        var payload = await reading.ReadAsync(
            Handle(),
            ChannelPostWindow.LastYear(DateTimeOffset.UnixEpoch),
            TestContext.Current.CancellationToken);

        return JsonNode.Parse(payload)!;
    }

    [Fact]
    public async Task ThePostsAreKeptWithTheirTextAndPictures()
    {
        var payload = await Read([Post(1, "شامبو بزيت الارجان", photos: 2)]);

        var posts = payload["posts"]!.AsArray();
        var post = Assert.Single(posts)!.AsObject();
        Assert.Equal(1, post["id"]!.GetValue<long>());
        Assert.Equal("شامبو بزيت الارجان", post["text"]!.GetValue<string>());
        Assert.Equal(2, post["media"]!.AsArray().Count);
        Assert.Equal("https://cdn/1/0.jpg", post["media"]![0]!["url"]!.GetValue<string>());
    }

    [Fact]
    public async Task TheReadsCoverageIsKeptBesideThePosts()
    {
        var payload = await Read([Post(1, "شامبو")], SourceNotice.Capped(SourceStopReason.PageCap, pages: 5, products: 40, pageCap: 5));

        Assert.Equal("Capped", payload["coverage"]!.GetValue<string>());
        Assert.False(payload["claimsFullHistory"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AReadThatRanOutSaysItCanClaimTheWholeHistory()
    {
        var payload = await Read([Post(1, "شامبو")], SourceNotice.Complete(pages: 2, products: 10, pageCap: 20));

        Assert.Equal("Complete", payload["coverage"]!.GetValue<string>());
        Assert.True(payload["claimsFullHistory"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AReadWithNoNoticeSaysUnknownRatherThanComplete()
    {
        // A source that never set a notice has told us nothing about its coverage; that is not the same as full coverage.
        var payload = await Read([Post(1, "شامبو")]);

        Assert.Equal("Unknown", payload["coverage"]!.GetValue<string>());
        Assert.False(payload["claimsFullHistory"]!.GetValue<bool>());
    }
}
