using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The wiring: posts are grouped first, one request carries a whole group, and anything the model is not
/// sure of reaches the pack marked for review instead of being trusted.
/// </summary>
public sealed class VisionPackBuilderTests
{
    private static ChannelHandle Handle() => ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();

    private static ChannelPost Pictures(long id, int photos) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), null,
            [.. Enumerable.Range(0, photos).Select(index => new PostMedia(MediaKind.Photo, $"https://cdn/{id}/{index}.jpg", index))]);

    private static ChannelPost Text(long id, string text) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), text, []);

    private static VisionPackBuilder Builder(IProductVisionReader reader, VisionOptions? options = null) =>
        new(reader, new AnyPictureFetcher(), options ?? new VisionOptions());

    [Fact]
    public async Task OneRequestCarriesAWholeRunOfPicturePostsAndItsDetails()
    {
        var reader = new RecordingReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "حلق فراشه", Confidence = 0.9 }],
        });

        var pack = await Builder(reader).BuildAsync(
            [Pictures(1, 10), Pictures(2, 10), Text(3, "سعر الدسته 40ج")],
            "EGP",
            TestContext.Current.CancellationToken);

        Assert.Equal(1, reader.Calls);
        // The default cap is ten pictures per request, so a 20-picture run still costs one request.
        Assert.Equal(10, reader.PicturesPerCall[0]);
        Assert.Equal(10, pack.Pictures.Count);
        var row = Assert.Single(pack.Entries);
        Assert.Equal("حلق فراشه", row.Name);
        Assert.Equal(DataStatus.Text, row.Status);
    }

    [Fact]
    public async Task PicturesPastTheRequestCapAreCountedRatherThanDroppedInSilence()
    {
        var reader = new RecordingReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "حلق فراشه", Confidence = 0.9 }],
        });

        // Twelve pictures in one group, and the request carries ten: the two left out are reported, not lost.
        var pack = await Builder(reader).BuildAsync([Pictures(1, 12)], "EGP", TestContext.Current.CancellationToken);

        Assert.Equal(10, reader.PicturesPerCall[0]);
        Assert.Equal(2, pack.PicturesNotRead);
        Assert.Equal(10, pack.Pictures.Count);
    }

    [Fact]
    public async Task AProductTheModelIsNotSureOfGoesToReview()
    {
        var reader = new RecordingReader(new VisionReading
        {
            Model = "stub",
            Products =
            [
                new VisionProduct { Name = "واضح", Confidence = 0.9 },
                new VisionProduct { Name = "مش واضح", Confidence = 0.3 },
            ],
        });

        var pack = await Builder(reader).BuildAsync([Pictures(1, 3), Text(2, "منتج")], "EGP", TestContext.Current.CancellationToken);

        Assert.Equal(2, pack.Entries.Count);
        Assert.Equal(DataStatus.Text, pack.Entries[0].Status);
        Assert.Equal(DataStatus.NeedsReview, pack.Entries[1].Status);
    }

    [Fact]
    public async Task AGroupTheModelCouldNotReadBecomesOneRowForAPerson()
    {
        var reader = new RecordingReader(VisionReading.Failed("stub", "the model's answer was not the agreed JSON"));

        var pack = await Builder(reader).BuildAsync([Pictures(1, 4), Pictures(2, 2), Text(3, "منتج")], "EGP", TestContext.Current.CancellationToken);

        var row = Assert.Single(pack.Entries);
        Assert.Equal(DataStatus.NeedsReview, row.Status);
        Assert.Null(row.Name);
        Assert.Equal(1, pack.ModelFailures);
        Assert.Equal(3, row.RepostCount);
    }

    [Fact]
    public async Task OnlyTheAgreedNumberOfPicturesGoesInOneRequest()
    {
        var reader = new RecordingReader(new VisionReading { Model = "stub", Products = [] });

        await Builder(reader, new VisionOptions { MaxPicturesPerRequest = 4 })
            .BuildAsync([Pictures(1, 10), Text(2, "منتج")], "EGP", TestContext.Current.CancellationToken);

        Assert.Equal(4, reader.PicturesPerCall[0]);
    }

    private sealed class RecordingReader : IProductVisionReader
    {
        private readonly VisionReading _reading;

        public RecordingReader(VisionReading reading) => _reading = reading;

        public string Name => "stub";

        public int Calls { get; private set; }

        public List<int> PicturesPerCall { get; } = [];

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken)
        {
            Calls++;
            PicturesPerCall.Add(images.Count);
            return Task.FromResult(_reading);
        }
    }

    private sealed class AnyPictureFetcher : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) =>
            Task.FromResult<byte[]?>([1, 2, 3]);
    }

    [Fact]
    public async Task APriceTheModelReadFromTheProductsOwnCodeIsRefusedAndTheRowGoesToReview()
    {
        var reader = new RecordingReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "شامبو", Sku = "SKU-40", Price = 40m, Confidence = 0.9 }],
        });

        var pack = await Builder(reader).BuildAsync([Pictures(1, 2), Text(2, "شامبو بزيت الارجان")], "EGP", TestContext.Current.CancellationToken);

        var row = Assert.Single(pack.Entries);
        Assert.Equal("شامبو", row.Name);
        // The digits are the product's code, so the row carries no price and a person looks at it. It does not
        // carry a price that came from a code, and it is not quietly left without one as though none was read.
        Assert.Null(row.UnitPrice);
        Assert.Equal(DataStatus.NeedsReview, row.Status);
    }

    [Fact]
    public async Task APriceOnThePictureIsUsedWhenItIsNotTheCodeAndTheCaptionHasNone()
    {
        var reader = new RecordingReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "شامبو", Sku = "SKU-77", Price = 40m, Confidence = 0.9 }],
        });

        var pack = await Builder(reader).BuildAsync([Pictures(1, 2), Text(2, "شامبو بزيت الارجان")], "EGP", TestContext.Current.CancellationToken);

        var row = Assert.Single(pack.Entries);
        Assert.Equal(40m, row.UnitPrice?.Amount);
        Assert.Equal("EGP", row.UnitPrice?.Currency);
        Assert.Equal(DataStatus.Text, row.Status);
    }

    [Fact]
    public async Task TheCaptionsPriceBeatsTheOneOnThePicture()
    {
        var reader = new RecordingReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "شامبو", Sku = "SKU-77", Price = 400m, Confidence = 0.9 }],
        });

        var pack = await Builder(reader).BuildAsync(
            [Pictures(1, 2), Text(2, "شامبو بزيت الارجان\nسعر الجمله 40 ج")],
            "EGP",
            TestContext.Current.CancellationToken);

        var row = Assert.Single(pack.Entries);
        Assert.Equal(40m, row.UnitPrice?.Amount);
        Assert.Equal(DataStatus.Text, row.Status);
    }
}
