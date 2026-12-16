using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The count of pictures nobody looked at belongs to the pack that is delivered, not to the reader that happened to
/// produce it. When the models fail the build falls back to the local reader, and that path used to deliver a pack with
/// no word about the pictures it left out. This test goes through the fallback on purpose.
/// </summary>
public sealed class FallbackPackCoverageTests
{
    private static ChannelHandle Handle() => ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();

    /// <summary>A greeting with a dozen pictures: the models fail on it, it is not a product, and the build falls
    /// back to the local reader with nothing to show for it - which is exactly the path that lost the count.</summary>
    private static ChannelPost Greeting(long id, int photos) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), "أهلاً بيكم في قناتنا",
            [.. Enumerable.Range(0, photos).Select(index => new PostMedia(MediaKind.Photo, $"https://cdn/{id}/{index}.jpg", index))]);

    [Fact]
    public async Task TheOcrFallbackStillSaysHowManyPicturesWereNotRead()
    {
        // Twelve pictures on one post, and a model that fails: the build falls back to the local reader, which looks
        // at one picture per post. Eleven were offered and not looked at, and the delivered pack has to say so.
        var handler = new BuildSanfBoxHandler(
            new OneChannelSource([Greeting(1, 12)]),
            new AnyFetcher(),
            new EmptyImageReader(),
            TimeProvider.System,
            new VisionPackBuilder(new FailingVisionReader(), new AnyFetcher(), new VisionOptions()));

        var result = await handler.HandleAsync(
            new BuildPackRequest(Handle(), ChannelPostWindow.LastYear(DateTimeOffset.UnixEpoch), ReadPictures: true) { Mode = PackMode.Vision },
            progress: null,
            TestContext.Current.CancellationToken);

        Assert.Equal(PackMode.Ocr, result.Mode);
        // Twelve offered, none read: the post is a greeting, so the local reader never fetched a picture from it.
        Assert.Equal(12, result.Document.PicturesNotRead);
        Assert.Equal(0, result.Document.Stats.PicturesRead);
        Assert.Contains("12 صورة", PackText.Coverage(result.Document), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASkippedPostCountsItsPicturesAsOfferedAndNotRead()
    {
        // A product post with three pictures (one is read) beside a greeting with two (none is read): four pictures
        // were offered and not looked at, and the difference between the two posts is the point of the test.
        var handler = new BuildSanfBoxHandler(
            new OneChannelSource([Pictures(1, 3), Greeting(2, 2)]),
            new AnyFetcher(),
            new EmptyImageReader(),
            TimeProvider.System,
            new VisionPackBuilder(new FailingVisionReader(), new AnyFetcher(), new VisionOptions()));

        var result = await handler.HandleAsync(
            new BuildPackRequest(Handle(), ChannelPostWindow.LastYear(DateTimeOffset.UnixEpoch), ReadPictures: true) { Mode = PackMode.Ocr },
            progress: null,
            TestContext.Current.CancellationToken);

        // The read side comes from what the reader actually fetched, so a skipped post contributes nothing read and
        // all of its pictures to the count.
        Assert.Equal(1, result.Document.Stats.PicturesRead);
        Assert.Equal(4, result.Document.PicturesNotRead);
    }

    private static ChannelPost Pictures(long id, int photos) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), "شامبو بزيت الارجان",
            [.. Enumerable.Range(0, photos).Select(index => new PostMedia(MediaKind.Photo, $"https://cdn/{id}/{index}.jpg", index))]);

    private sealed class OneChannelSource(IReadOnlyList<ChannelPost> posts) : IChannelSource
    {
        public string Name => "stub";

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(handle, "متجر", "", [], null, null)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            SanfBox.Domain.Sources.ChannelReadState state,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var post in posts)
            {
                yield return post;
                await Task.Yield();
            }
        }
    }

    private sealed class AnyFetcher : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(new byte[] { 1, 2, 3 });
    }

    private sealed class EmptyImageReader : IProductImageReader
    {
        public Task<ProductImageReading> ReadAsync(byte[] image, string? postText, int? textUnitsPerCarton, CancellationToken cancellationToken) =>
            Task.FromResult(new ProductImageReading());
    }

    private sealed class FailingVisionReader : IProductVisionReader
    {
        public string Name => "stub";

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken) =>
            Task.FromResult(VisionReading.Failed("stub", "the model refused"));
    }
}
