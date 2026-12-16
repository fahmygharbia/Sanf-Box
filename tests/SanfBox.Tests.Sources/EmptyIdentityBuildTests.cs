using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The hole the empty-supplier guard closes, tested at the level it was on: a build whose source carries a default
/// ChannelHandle. The clusterer keeps such pictures apart, and this proves the handler never lets them reach it - the
/// build is refused by name, so there are no rows to merge in the first place.
/// </summary>
public sealed class EmptyIdentityBuildTests
{
    [Fact]
    public async Task ABuildWhoseSourceHasNoIdentityIsRefusedRatherThanMergingEverything()
    {
        var handler = new BuildSanfBoxHandler(
            new NamelessSource(),
            new AnyFetcher(),
            new EmptyReader(),
            TimeProvider.System);

        var error = await Assert.ThrowsAsync<PackBuildException>(() => handler.HandleAsync(
            new BuildPackRequest(default, ChannelPostWindow.LastYear(DateTimeOffset.UnixEpoch), ReadPictures: true),
            progress: null,
            TestContext.Current.CancellationToken));

        // Named, and the same sentence a person can act on - not a crash and not a pack with every supplier in one row.
        Assert.Contains("هوية", error.Message, StringComparison.Ordinal);
    }

    private sealed class NamelessSource : IChannelSource
    {
        public string Name => "stub";

        // A lookup that says Found but carries no handle: exactly what a caller bypassing the front-end produces.
        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(default, "متجر", "", [], null, null)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            SanfBox.Domain.Sources.ChannelReadState state,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            yield return new ChannelPost(default, 1, DateTimeOffset.UnixEpoch, "شامبو بزيت الارجان", []);
            await Task.Yield();
        }
    }

    private sealed class AnyFetcher : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
    }

    private sealed class EmptyReader : IProductImageReader
    {
        public Task<ProductImageReading> ReadAsync(byte[] image, string? postText, int? textUnitsPerCarton, CancellationToken cancellationToken) =>
            Task.FromResult(new ProductImageReading());
    }
}
