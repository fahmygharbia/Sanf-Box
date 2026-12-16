using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The plan's named cases, one fixture each: a picture showing several products, a picture that cannot be fetched
/// beside ones that can, and a model that answers one group and refuses the next. Each of them is a way a pack can be
/// quietly wrong - a missing product, a missing picture, or a failure that swallows the rows that did arrive.
/// </summary>
public sealed class VisionAcceptanceFixtures
{
    private static ChannelHandle Handle() => ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();

    private static ChannelPost Pictures(long id, int photos) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), null,
            [.. Enumerable.Range(0, photos).Select(index => new PostMedia(MediaKind.Photo, $"https://cdn/{id}/{index}.jpg", index))]);

    private static ChannelPost Text(long id, string text) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), text, []);

    [Fact]
    public async Task OnePictureShowingTwoProductsBecomesTwoRowsPointingAtThatPicture()
    {
        // A collage: both products are in picture one, and the model says so by position.
        var reader = new FixedReader(new VisionReading
        {
            Model = "stub",
            Products =
            [
                new VisionProduct { Name = "شامبو", Confidence = 0.9, ImageIndexes = [1] },
                new VisionProduct { Name = "بلسم", Confidence = 0.9, ImageIndexes = [1] },
            ],
        });

        var pack = await new VisionPackBuilder(reader, new AnyFetcher(), new VisionOptions())
            .BuildAsync([Pictures(1, 1), Text(2, "شامبو وبلسم")], "EGP", TestContext.Current.CancellationToken);

        Assert.Equal(2, pack.Entries.Count);
        Assert.All(pack.Entries, row => Assert.Equal("https://cdn/1/0.jpg", row.ImageUrl));
        Assert.Equal(["شامبو", "بلسم"], pack.Entries.Select(row => row.Name).ToArray());
    }

    [Fact]
    public async Task APictureThatFailsToFetchCountsAsOneNotReadAndTheOthersStillDo()
    {
        // Three distinct pictures offered, the cap is ten so nothing was cut, and one fetch fails: exactly one picture
        // was not read, and the buyer gets that one number rather than a story about why.
        var fetcher = new PartlyBrokenFetcher("https://cdn/1/1.jpg");
        var reader = new FixedReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "شامبو", Confidence = 0.9, ImageIndexes = [1] }],
        });

        var pack = await new VisionPackBuilder(reader, fetcher, new VisionOptions())
            .BuildAsync([Pictures(1, 3), Text(2, "شامبو")], "EGP", TestContext.Current.CancellationToken);

        Assert.Equal(2, pack.Pictures.Count);
        Assert.Equal(1, pack.PicturesNotRead);
    }

    [Fact]
    public async Task TheSamePicturePostedTwiceIsFetchedOnce()
    {
        // Two posts, two groups, one URL: the bytes are fetched once and reused, so a reposted photo is not paid for
        // twice. The request still carries it in each group, which is what the model's positions refer to.
        var shared = new ChannelPost(Handle(), 1, DateTimeOffset.UnixEpoch.AddMinutes(1), "شامبو", [new PostMedia(MediaKind.Photo, "https://cdn/same.jpg", 0)]);
        var again = new ChannelPost(Handle(), 2, DateTimeOffset.UnixEpoch.AddMinutes(2), "بلسم", [new PostMedia(MediaKind.Photo, "https://cdn/same.jpg", 0)]);
        var fetcher = new CountingFetcher();
        var reader = new FixedReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "شامبو", Confidence = 0.9, ImageIndexes = [1] }],
        });

        var pack = await new VisionPackBuilder(reader, fetcher, new VisionOptions())
            .BuildAsync([shared, again], "EGP", TestContext.Current.CancellationToken);

        Assert.Equal(1, fetcher.Calls);
        Assert.Single(pack.Pictures);
        Assert.Equal(0, pack.PicturesNotRead);
    }

    [Fact]
    public async Task TheSamePicturePostedTwiceIsOneOfferedPictureAndNothingUnread()
    {
        var shared = new ChannelPost(Handle(), 1, DateTimeOffset.UnixEpoch.AddMinutes(1), null, [new PostMedia(MediaKind.Photo, "https://cdn/same.jpg", 0)]);
        var again = new ChannelPost(Handle(), 2, DateTimeOffset.UnixEpoch.AddMinutes(2), "شامبو", [new PostMedia(MediaKind.Photo, "https://cdn/same.jpg", 0)]);
        var reader = new FixedReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "شامبو", Confidence = 0.9, ImageIndexes = [1] }],
        });

        var pack = await new VisionPackBuilder(reader, new AnyFetcher(), new VisionOptions())
            .BuildAsync([shared, again], "EGP", TestContext.Current.CancellationToken);

        // One distinct picture was offered and it was read, so nothing is unread - a URL repeated across posts must not
        // inflate the offered side.
        Assert.Single(pack.Pictures);
        Assert.Equal(0, pack.PicturesNotRead);
    }

    [Fact]
    public async Task APictureThatCannotBeFetchedDoesNotTakeTheOthersWithIt()
    {
        var fetcher = new PartlyBrokenFetcher("https://cdn/1/1.jpg");
        var reader = new FixedReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "شامبو", Confidence = 0.9, ImageIndexes = [1] }],
        });

        var pack = await new VisionPackBuilder(reader, fetcher, new VisionOptions())
            .BuildAsync([Pictures(1, 3), Text(2, "شامبو")], "EGP", TestContext.Current.CancellationToken);

        // One picture failed and is counted; the two that arrived still reached the model and the row still exists.
        Assert.Equal(1, pack.PictureFailures);
        Assert.Equal(2, pack.Pictures.Count);
        Assert.Equal(2, reader.PicturesPerCall[0]);
        Assert.Single(pack.Entries);
    }

    [Fact]
    public async Task AGroupTheModelRefusesDoesNotSwallowTheGroupItAnswered()
    {
        // The first group is answered, the second is refused. The rows from the first must survive, and the refused
        // group becomes a row for a person rather than nothing at all.
        var reader = new AnsweringThenRefusingReader();

        var pack = await new VisionPackBuilder(reader, new AnyFetcher(), new VisionOptions())
            .BuildAsync(
                [Pictures(1, 1), Text(2, "شامبو بزيت الارجان"), Pictures(3, 1), Text(4, "بلسم بالبروتين")],
                "EGP",
                TestContext.Current.CancellationToken);

        Assert.Equal(2, pack.Entries.Count);
        Assert.Equal("شامبو", pack.Entries[0].Name);
        Assert.Equal(DataStatus.Text, pack.Entries[0].Status);
        // The refused group keeps a row, in review, with no invented name.
        Assert.Null(pack.Entries[1].Name);
        Assert.Equal(DataStatus.NeedsReview, pack.Entries[1].Status);
        Assert.Equal(1, pack.ModelFailures);
        Assert.NotNull(pack.ReaderFailure);
    }

    private sealed class AnyFetcher : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(new byte[] { 1, 2, 3 });
    }

    private sealed class CountingFetcher : IImageFetcher
    {
        public int Calls { get; private set; }

        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<byte[]?>(new byte[] { 1, 2, 3 });
        }
    }

    private sealed class PartlyBrokenFetcher(string broken) : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) =>
            Task.FromResult(url == broken ? null : new byte[] { 1, 2, 3 });
    }

    private sealed class FixedReader(VisionReading reading) : IProductVisionReader
    {
        public string Name => "stub";

        public List<int> PicturesPerCall { get; } = [];

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken)
        {
            PicturesPerCall.Add(images.Count);
            return Task.FromResult(reading);
        }
    }

    private sealed class AnsweringThenRefusingReader : IProductVisionReader
    {
        private int _calls;

        public string Name => "stub";

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken) =>
            Task.FromResult(++_calls == 1
                ? new VisionReading { Model = "stub", Products = [new VisionProduct { Name = "شامبو", Confidence = 0.9 }] }
                : VisionReading.Failed("stub", "the answer was not JSON"));
    }
}
