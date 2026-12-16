using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A read that fails after it already has posts is partial, not fatal: the pack is built from what was read and prints
/// that it was partial, naming the page. A read that fails before it has anything is still a refusal, because there is
/// nothing to build a pack from.
/// </summary>
public sealed class PartialChannelReadTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 21, 0, 0, TimeSpan.Zero);

    private static ChannelHandle Handle() =>
        ChannelHandle.TryCreate("kidsworldstore", out var handle, out _) ? handle : throw new InvalidOperationException();

    /// <summary>A channel that hands over its posts and then fails on the page after them.</summary>
    private sealed class FailingChannel(int postsBeforeFailing) : IChannelSource
    {
        public string Name => "test";

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(handle, "مكتب", "مكتب", [], null, 100)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            ChannelReadState state,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            for (var index = 1; index <= postsBeforeFailing; index++)
            {
                yield return new ChannelPost(handle, index, Now.AddDays(-index), $"شامبو {index} بـ 40 جنيه", []);
                await Task.Yield();
            }

            state.Notice = SourceNotice.Partial(SourceStopReason.PageFailed, 1, postsBeforeFailing, 10, "صفحة 2 مش رجعت");
            throw new ChannelSourceException(ChannelSourceFault.Unavailable, "Telegram answered 500 while reading page 2.");
        }

        public IAsyncEnumerable<ChannelPost> ReadPostsAsync(ChannelHandle handle, ChannelPostWindow window, CancellationToken cancellationToken) =>
            ReadPostsAsync(handle, window, new ChannelReadState(), cancellationToken);
    }

    private sealed class NoPictures : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
    }

    private sealed class NoReader : IProductImageReader
    {
        public Task<ProductImageReading> ReadAsync(byte[] image, string? postText, int? textUnitsPerCarton, CancellationToken cancellationToken) =>
            Task.FromResult(new ProductImageReading { ReaderAvailable = false });
    }

    private static BuildSanfBoxHandler Handler(int postsBeforeFailing) =>
        new(new FailingChannel(postsBeforeFailing), new NoPictures(), new NoReader(), TimeProvider.System);

    private static BuildPackRequest Request() =>
        new(Handle(), new ChannelPostWindow(Now.AddYears(-1), Now, 100), ReadPictures: false);

    [Fact]
    public async Task AReadThatFailsAfterItsFirstPageStillBuildsAPackAndSaysItWasPartial()
    {
        var result = await Handler(postsBeforeFailing: 2).HandleAsync(Request(), progress: null, TestContext.Current.CancellationToken);

        Assert.Equal(2, result.Posts.Count);
        Assert.NotNull(result.Document.Coverage);
        Assert.Equal(SourceCompleteness.Partial, result.Document.Coverage!.Completeness);
        Assert.False(result.Document.Coverage.ClaimsFullHistory);
        Assert.Contains("2", result.Document.Coverage.Sentence!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AReadThatFailsBeforeAnythingIsRefused()
    {
        await Assert.ThrowsAsync<ChannelSourceException>(() =>
            Handler(postsBeforeFailing: 0).HandleAsync(Request(), progress: null, TestContext.Current.CancellationToken));
    }
}
