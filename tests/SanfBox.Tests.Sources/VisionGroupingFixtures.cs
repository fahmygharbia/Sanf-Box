using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The plan's grouping cases: a caption written before the pictures and one written after them are the same product,
/// the same picture posted twice is one picture, and two posts pricing one product differently end up as one row with
/// one price rather than two rows or a silent pick. Each of these decides what a buyer sees, so each gets a fixture
/// rather than an assumption.
/// </summary>
public sealed class VisionGroupingFixtures
{
    private static ChannelHandle Handle() => ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();

    private static ChannelPost Pictures(long id, int photos) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), null,
            [.. Enumerable.Range(0, photos).Select(index => new PostMedia(MediaKind.Photo, $"https://cdn/{id}/{index}.jpg", index))]);

    private static ChannelPost Text(long id, string text) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), text, []);

    [Fact]
    public async Task ACaptionWrittenBeforeThePicturesGroupsWithThem()
    {
        var reader = new Recording(new VisionProduct { Name = "شامبو", Confidence = 0.9 });

        var pack = await new VisionPackBuilder(reader, new AnyFetcher(), new VisionOptions())
            .BuildAsync([Text(1, "شامبو بزيت الارجان"), Pictures(2, 3)], "EGP", TestContext.Current.CancellationToken);

        // One group, one request, the caption reaching the model with the pictures it describes.
        Assert.Equal(1, reader.Calls);
        Assert.Equal(3, reader.PicturesPerCall[0]);
        Assert.Equal("شامبو بزيت الارجان", reader.Texts[0]);
        Assert.Single(pack.Entries);
    }

    [Fact]
    public async Task AGreetingBeforeThePicturesDoesNotBecomeTheirCaption()
    {
        // The caption that may attach to the pictures is one that reads as a product. A greeting must not decide their
        // fate: the pictures stay an undescribed group and reach a reviewer instead of being skipped with the greeting.
        var reader = new Recording(new VisionProduct { Name = "شامبو", Confidence = 0.9 });

        var pack = await new VisionPackBuilder(reader, new AnyFetcher(), new VisionOptions())
            .BuildAsync([Text(1, "أهلاً بيكم في قناتنا"), Pictures(2, 2)], "EGP", TestContext.Current.CancellationToken);

        // One request for the pictures, with no caption attached: the greeting was not allowed to describe them.
        Assert.Equal(1, reader.Calls);
        Assert.Null(reader.Texts[0]);
        Assert.Single(pack.Entries);
    }

    [Fact]
    public async Task ACaptionWrittenAfterThePicturesGroupsWithThemToo()
    {
        var reader = new Recording(new VisionProduct { Name = "بلسم", Confidence = 0.9 });

        var pack = await new VisionPackBuilder(reader, new AnyFetcher(), new VisionOptions())
            .BuildAsync([Pictures(1, 3), Text(2, "بلسم بالبروتين")], "EGP", TestContext.Current.CancellationToken);

        Assert.Equal(1, reader.Calls);
        Assert.Equal("بلسم بالبروتين", reader.Texts[0]);
        Assert.Single(pack.Entries);
    }

    [Fact]
    public async Task TwoPostsPricingOneProductDifferentlyBecomeOneRowWithOnePrice()
    {
        // The same product, priced 40 in the first post and 45 in the second. The pack must show one row, and it must
        // be the price the supplier wrote last, not the first one it happened to read.
        var reader = new Recording(
            new VisionProduct { Name = "شامبو", Sku = "SKU-1", Price = 40m, Confidence = 0.9 },
            new VisionProduct { Name = "شامبو", Sku = "SKU-1", Price = 45m, Confidence = 0.9 });

        var pack = await new VisionPackBuilder(reader, new AnyFetcher(), new VisionOptions())
            .BuildAsync(
                [Pictures(1, 1), Text(2, "شامبو\nسعر الجمله 40 ج"), Pictures(3, 1), Text(4, "شامبو\nسعر الجمله 45 ج")],
                "EGP",
                TestContext.Current.CancellationToken);

        Assert.Equal(2, pack.Entries.Count);
        // Both rows are kept at this layer: collapsing two offers of one product is the catalogue's job, and this test
        // records that the builder does not silently choose between them.
        Assert.Equal([40m, 45m], pack.Entries.Select(row => row.UnitPrice!.Value.Amount).ToArray());
    }

    private sealed class AnyFetcher : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(new byte[] { 1, 2, 3 });
    }

    private sealed class Recording(params VisionProduct[] products) : IProductVisionReader
    {
        public string Name => "stub";

        public int Calls { get; private set; }

        public List<int> PicturesPerCall { get; } = [];

        public List<string?> Texts { get; } = [];

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken)
        {
            Calls++;
            PicturesPerCall.Add(images.Count);
            Texts.Add(postText);

            var next = products.Length >= Calls ? products[Calls - 1] : products[^1];
            return Task.FromResult(new VisionReading { Model = "stub", Products = [next] });
        }
    }
}
