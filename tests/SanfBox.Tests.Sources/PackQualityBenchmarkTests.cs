using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Sources;

/// <summary>
/// SP-009 asks for a held-out benchmark with real precision and recall denominators. This is the smallest honest version
/// of one: a fixed set of synthetic supplier posts, the real handler, and the numbers computed rather than asserted by
/// eye. It is deliberately small and it is not a claim about real supplier data - it is the harness and the arithmetic,
/// so that a larger set of authorised groups can be dropped in without changing how the score is worked out.
///
/// Precision here means: of the rows the build produced, how many were products the set says exist. Recall means: of the
/// products the set says exist, how many the build found. Both are counted by name, because a row with the right product
/// and the wrong name is a row a buyer cannot use.
/// </summary>
public sealed class PackQualityBenchmarkTests
{
    private static ChannelHandle Handle() => ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();

    private static ChannelPost Text(long id, string text) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), text, []);

    private static ChannelPost Pictures(long id, int photos) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), null,
            [.. Enumerable.Range(0, photos).Select(index => new PostMedia(MediaKind.Photo, $"https://cdn/{id}/{index}.jpg", index))]);

    [Fact]
    public async Task TheBenchmarkScoresTheProductsItFoundAgainstTheOnesTheSetSaysExist()
    {
        // What this set says the channel holds: three products, and two posts that are not products at all.
        string[] expected = ["شامبو بزيت الارجان", "بلسم بالبروتين", "كريم مرطب"];
        var posts = new List<ChannelPost>
        {
            Text(1, "شامبو بزيت الارجان\nسعر الجمله 40 ج"),
            Text(2, "أهلاً بيكم في قناتنا"),
            Text(3, "عرض اليوم خصم ٢٠٪"),
            Text(4, "بلسم بالبروتين\nسعر الجمله 45 ج"),
            Text(5, "كريم مرطب\nسعر الجمله 60 ج"),
        };

        var handler = new BuildSanfBoxHandler(new OneChannelSource(posts), new NoFetcher(), new NoImageReader(), TimeProvider.System);
        var result = await handler.HandleAsync(
            new BuildPackRequest(Handle(), ChannelPostWindow.LastYear(DateTimeOffset.UnixEpoch), ReadPictures: false),
            progress: null,
            TestContext.Current.CancellationToken);

        // Every row the build produced, names included, with no filter before the count: a row with no name is still a
        // row that came out of the reader.
        var score = BenchmarkScore.Of(result.Document.Products.Select(product => product.Name), expected);

        // The greeting and the bare offer must not become rows: that is what precision is measuring here.
        Assert.True(score.Precision == 1d, $"precision {score.Precision:P0}: produced {score.Produced}, matched {score.Matched} of {score.Expected}");
        Assert.True(score.Recall == 1d, $"recall {score.Recall:P0}: produced {score.Produced}, matched {score.Matched} of {score.Expected}");
        Assert.Equal(3, result.Document.Products.Count);
    }

    /// <summary>
    /// The defect, kept visible: the old arithmetic dropped nameless rows before the denominator, so a row the reader
    /// produced and could not name simply vanished from the score. Here it is one of two rows and it does not match.
    /// </summary>
    [Fact]
    public void ANamelessRowCountsInTheDenominator()
    {
        string?[] produced = [null, "شامبو بزيت الارجان"];
        string[] expected = ["شامبو بزيت الارجان"];

        // What the old code computed: filter the blanks out, then divide.
        var oldFound = produced.Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name!).ToList();
        var oldPrecision = (double)oldFound.Count(name => expected.Contains(name, StringComparer.Ordinal)) / oldFound.Count;
        Assert.Equal(1d, oldPrecision);

        var score = BenchmarkScore.Of(produced, expected);

        Assert.Equal(2, score.Produced);
        Assert.Equal(1, score.Matched);
        Assert.Equal(0.5d, score.Precision);
        Assert.Equal(1d, score.Recall);
    }

    /// <summary>
    /// The other defect: matching asked whether each found name appeared anywhere in the expected set, so one name could
    /// satisfy the same expected product twice and the missing product went unreported.
    /// </summary>
    [Fact]
    public void ADuplicateCannotStandInForAMissingProduct()
    {
        string?[] produced = ["شامبو بزيت الارجان", "شامبو بزيت الارجان"];
        string[] expected = ["شامبو بزيت الارجان", "بلسم بالبروتين"];

        // What the old code computed: count the hits, not the matches.
        var oldTruePositives = produced.Count(name => expected.Contains(name!, StringComparer.Ordinal));
        Assert.Equal(1d, (double)oldTruePositives / expected.Length);
        Assert.Equal(1d, (double)oldTruePositives / produced.Length);

        var score = BenchmarkScore.Of(produced, expected);

        Assert.Equal(1, score.Matched);
        Assert.Equal(0.5d, score.Precision);
        Assert.Equal(0.5d, score.Recall);
    }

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

    private sealed class NoFetcher : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
    }

    private sealed class NoImageReader : IProductImageReader
    {
        public Task<ProductImageReading> ReadAsync(byte[] image, string? postText, int? textUnitsPerCarton, CancellationToken cancellationToken) =>
            Task.FromResult(new ProductImageReading());
    }
}
