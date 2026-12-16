using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Infrastructure.Vision;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The plan asks for a validated vision schema with uncertainty per field. One confidence for a whole entry cannot
/// say "the name is clear and the price is a guess", so it either throws a good name away with a bad price or trusts
/// the guess. These tests hold the three parts of that: the answer's own shape, the parser that reads it, and the
/// builder that refuses one field without refusing the row.
/// </summary>
public sealed class VisionFieldConfidenceTests
{
    private static ChannelHandle Handle() => ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();

    private static ChannelPost Pictures(long id, int photos) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), null,
            [.. Enumerable.Range(0, photos).Select(index => new PostMedia(MediaKind.Photo, $"https://cdn/{id}/{index}.jpg", index))]);

    private static ChannelPost Text(long id, string text) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), text, []);

    [Fact]
    public void TheAnswerCarriesAConfidencePerField()
    {
        var answer = "{\"products\":[{\"name\":\"شامبو\",\"sku\":\"SKU-77\",\"price\":40,\"quantity\":12,\"confidence\":0.8,"
            + "\"fields\":{\"name\":0.95,\"sku\":0.9,\"price\":0.3,\"quantity\":0.85},\"images\":[1]}]}";

        Assert.True(VisionJson.TryRead(answer, out var products));
        var product = Assert.Single(products);
        Assert.Equal(0.95, product.ConfidenceOf(VisionField.Name));
        Assert.Equal(0.3, product.ConfidenceOf(VisionField.Price));
        Assert.Equal(0.85, product.ConfidenceOf(VisionField.Quantity));
    }

    [Fact]
    public void AnAnswerWithoutPerFieldConfidenceFallsBackToTheEntry()
    {
        var answer = "{\"products\":[{\"name\":\"شامبو\",\"confidence\":0.8,\"images\":[1]}]}";

        Assert.True(VisionJson.TryRead(answer, out var products));
        var product = Assert.Single(products);
        Assert.Equal(0.8, product.ConfidenceOf(VisionField.Name));
        Assert.Equal(0.8, product.ConfidenceOf(VisionField.Price));
    }

    [Fact]
    public void AConfidenceOutsideZeroToOneIsIgnoredRatherThanTrusted()
    {
        var answer = "{\"products\":[{\"name\":\"شامبو\",\"confidence\":0.8,\"fields\":{\"price\":7},\"images\":[1]}]}";

        Assert.True(VisionJson.TryRead(answer, out var products));
        var product = Assert.Single(products);
        // 7 is not a confidence; the entry's own number stands instead of a number that would pass any floor.
        Assert.Equal(0.8, product.ConfidenceOf(VisionField.Price));
    }

    [Fact]
    public async Task APriceTheModelIsUnsureOfIsLeftOutAndTheRowGoesToReview()
    {
        var reader = new FixedReader(new VisionReading
        {
            Model = "stub",
            Products =
            [
                new VisionProduct
                {
                    Name = "شامبو",
                    Price = 40m,
                    Confidence = 0.9,
                    NameConfidence = 0.95,
                    PriceConfidence = 0.2,
                },
            ],
        });

        var pack = await new VisionPackBuilder(reader, new AnyFetcher(), new VisionOptions())
            .BuildAsync([Pictures(1, 2), Text(2, "شامبو بزيت الارجان")], "EGP", TestContext.Current.CancellationToken);

        var row = Assert.Single(pack.Entries);
        // The name was read plainly, so it stands. The price was a guess, so it does not.
        Assert.Equal("شامبو", row.Name);
        Assert.Null(row.UnitPrice);
        Assert.Equal(DataStatus.NeedsReview, row.Status);
    }

    [Fact]
    public void ASkuTheModelCopiedInArabicDigitsIsStoredAsAscii()
    {
        var answer = "{\"products\":[{\"name\":\"شامبو\",\"sku\":\"SKU-٤٠\",\"confidence\":0.9,\"images\":[1]}]}";

        Assert.True(VisionJson.TryRead(answer, out var products));
        Assert.Equal("SKU-40", Assert.Single(products).Sku);
    }

    [Fact]
    public void TheSizesOneProductComesInAreReadAsVariantsOfThatProduct()
    {
        var answer = "{\"products\":[{\"name\":\"تيشيرت\",\"confidence\":0.9,\"variants\":[\"S\",\"M\",\"٤٠\"],\"images\":[1]}]}";

        Assert.True(VisionJson.TryRead(answer, out var products));
        Assert.Equal(["S", "M", "40"], Assert.Single(products).Variants);
    }

    [Fact]
    public async Task OneProductWithThreeSizesIsOneRowCarryingThreeVariants()
    {
        var reader = new FixedReader(new VisionReading
        {
            Model = "stub",
            Products = [new VisionProduct { Name = "تيشيرت", Confidence = 0.9, Variants = ["S", "M", "L"] }],
        });

        var pack = await new VisionPackBuilder(reader, new AnyFetcher(), new VisionOptions())
            .BuildAsync([Pictures(1, 2), Text(2, "تيشيرت قطن")], "EGP", TestContext.Current.CancellationToken);

        // One row, three variants: three rows would be three products the supplier does not sell.
        var row = Assert.Single(pack.Entries);
        Assert.Equal(["S", "M", "L"], row.Variants);
    }

    [Fact]
    public void ThePromptAsksForAPriceOnlyWhenItIsWrittenAsOneAndForConfidencePerField()
    {
        Assert.Contains("price tag", VisionPrompt.Instructions, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("product's own code is not a price", VisionPrompt.Instructions, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"fields\"", VisionPrompt.Instructions, StringComparison.Ordinal);
        Assert.Contains("\"variants\"", VisionPrompt.Instructions, StringComparison.Ordinal);
    }

    private sealed class AnyFetcher : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(new byte[] { 1, 2, 3 });
    }

    private sealed class FixedReader(VisionReading reading) : IProductVisionReader
    {
        public string Name => "stub";

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken) =>
            Task.FromResult(reading);
    }
}
