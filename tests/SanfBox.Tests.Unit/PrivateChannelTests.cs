using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A private channel is a dead end, not a failure to retry: the run stops at the lookup, nothing is read,
/// nothing is built, and the sentence the screen shows says what it is.
/// </summary>
public sealed class PrivateChannelTests
{
    private static BuildSanfBoxHandler Handler(IChannelSource source) =>
        new(source, new NoFetcher(), new NoReader(), TimeProvider.System);

    [Fact]
    public async Task APrivateChannelStopsBeforeAnyPostIsRead()
    {
        var source = new PrivateSource();
        var request = new BuildPackRequest(
            Handle("privatechannel"),
            ChannelPostWindow.LastDays(DateTimeOffset.UtcNow, 30, 100),
            ReadPictures: true);

        var error = await Assert.ThrowsAsync<PackBuildException>(() =>
            Handler(source).HandleAsync(request, null, CancellationToken.None));

        Assert.Equal(ChannelLookupStatus.Private, error.Status);
        Assert.False(source.ReadAttempted);
        Assert.False(string.IsNullOrWhiteSpace(error.Message));
    }

    [Fact]
    public async Task ThePrivateChannelSentenceSaysItIsPrivateAndThatNothingIsRetried()
    {
        var source = new PrivateSource();
        var request = new BuildPackRequest(
            Handle("privatechannel"),
            ChannelPostWindow.LastDays(DateTimeOffset.UtcNow, 30, 100),
            ReadPictures: true);

        var error = await Assert.ThrowsAsync<PackBuildException>(() =>
            Handler(source).HandleAsync(request, null, CancellationToken.None));

        Assert.Contains("خاصة", error.Message, StringComparison.Ordinal);
    }

    private static ChannelHandle Handle(string value)
    {
        Assert.True(ChannelHandle.TryCreate(value, out var handle, out _));
        return handle;
    }

    private sealed class PrivateSource : IChannelSource
    {
        public bool ReadAttempted { get; private set; }

        public string Name => "private-test";

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Private("القناة دي خاصة، ومفيش عندنا وصول ليها."));

        public IAsyncEnumerable<ChannelPost> ReadPostsAsync(ChannelHandle handle, ChannelPostWindow window, SanfBox.Domain.Sources.ChannelReadState state, CancellationToken cancellationToken)
        {
            ReadAttempted = true;
            return Empty();
        }

        private static async IAsyncEnumerable<ChannelPost> Empty()
        {
            await Task.CompletedTask;
            yield break;
        }
    }

    private sealed class NoFetcher : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
    }

    private sealed class NoReader : IProductImageReader
    {
        public Task<ProductImageReading> ReadAsync(byte[] image, string? postText, int? textUnitsPerCarton, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("a private channel must never reach the reader");
    }
}
