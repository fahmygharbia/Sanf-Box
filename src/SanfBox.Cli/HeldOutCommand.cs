using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Cli;

/// <summary>
/// Scores the extraction over a held-out set that does not live in this repository: a folder holding the posts a channel
/// published and the products a person says it holds. The number it prints is precision and recall counted by
/// <see cref="BenchmarkScore"/>, which is the same arithmetic the suite's benchmark uses, so the day a real set arrives
/// there is nothing to write - the folder is pointed at and the number comes out.
///
/// Nothing here reaches the network. A post's pictures are files in the same folder, and a picture the set names and the
/// folder does not hold is counted as unread rather than quietly dropped.
/// </summary>
public static class HeldOutCommand
{
    public const string Usage =
        "  sanfbox --held-out <dir>   Score the extraction over a held-out set: precision and recall, counted\n"
        + "                              <dir>/posts.json:    [{\"id\":1,\"text\":\"…\",\"pictures\":[\"p1.jpg\"]}]\n"
        + "                              <dir>/expected.json: [\"product name\", …]\n"
        + "                              The set itself never enters this repository.\n";

    public static async Task<int> RunAsync(
        string directory,
        IProductImageReader reader,
        TextWriter output,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(output);

        var postsFile = Path.Combine(directory, "posts.json");
        var expectedFile = Path.Combine(directory, "expected.json");

        foreach (var file in new[] { postsFile, expectedFile })
        {
            if (!File.Exists(file))
            {
                output.WriteLine("no " + Path.GetFileName(file) + " in " + directory + ": a held-out set is the posts and the products a person says they hold.");
                return 2;
            }
        }

        List<HeldOutPost> set;
        List<string> expected;
        try
        {
            set = HeldOutPost.Read(await File.ReadAllTextAsync(postsFile, cancellationToken).ConfigureAwait(false));
            expected = JsonSerializer.Deserialize<List<string>>(await File.ReadAllTextAsync(expectedFile, cancellationToken).ConfigureAwait(false)) ?? [];
        }
        catch (JsonException error)
        {
            output.WriteLine("the set could not be read: " + error.Message);
            return 2;
        }

        if (set.Count == 0)
        {
            output.WriteLine("the set holds no posts, so there is nothing to score.");
            return 2;
        }

        // A handle the product accepts, because this runner is a fixture label and not a channel anybody can type: it was
        // "held-out", which the validator refuses for its hyphen, and it only ever ran because the old canonicaliser deleted
        // the hyphen and called it "heldout". What the set scores is the posts and the products, never the handle, so the
        // label moves to the form the product accepts rather than the corpus gaining a case that cannot be scored.
        var handle = ChannelHandle.TryCreate("heldout", out var created, out _)
            ? created
            : throw new InvalidOperationException("the held-out fixture handle is not a handle the product accepts");
        var posts = set.Select(post => post.ToPost(handle)).ToList();
        var pictures = set.Any(post => post.Pictures.Count > 0);

        var handler = new BuildSanfBoxHandler(
            new FolderSource(posts),
            new FolderFetcher(directory),
            reader,
            TimeProvider.System);

        var result = await handler.HandleAsync(
            new BuildPackRequest(handle, ChannelPostWindow.LastYear(DateTimeOffset.UtcNow.AddYears(-1)), ReadPictures: pictures),
            progress: null,
            cancellationToken).ConfigureAwait(false);

        var produced = result.Document.Products.Select(product => product.Name).ToList();
        var score = BenchmarkScore.Of(produced, expected);

        output.WriteLine("held-out set: " + directory);
        output.WriteLine(
            "posts: " + set.Count.ToString(CultureInfo.InvariantCulture)
            + "   pictures: " + (pictures ? "read from the folder" : "none in this set"));
        output.WriteLine(
            "produced: " + score.Produced.ToString(CultureInfo.InvariantCulture)
            + "   matched: " + score.Matched.ToString(CultureInfo.InvariantCulture)
            + "   expected: " + score.Expected.ToString(CultureInfo.InvariantCulture));
        output.WriteLine(
            "precision: " + score.Precision.ToString("P1", CultureInfo.InvariantCulture)
            + "   recall: " + score.Recall.ToString("P1", CultureInfo.InvariantCulture));

        foreach (var name in produced)
        {
            output.WriteLine("  read: " + (string.IsNullOrWhiteSpace(name) ? "(no name)" : name));
        }

        var found = produced.Where(name => name is { Length: > 0 }).Select(name => name!.Trim()).ToList();
        foreach (var missing in expected.Where(name => !found.Contains(name, StringComparer.Ordinal)))
        {
            output.WriteLine("  missed: " + missing);
        }

        return 0;
    }

    /// <summary>One post from the set: what it said, and the pictures in the folder it carried.</summary>
    private sealed record HeldOutPost(long Id, string? Text, IReadOnlyList<string> Pictures)
    {
        public ChannelPost ToPost(ChannelHandle handle) => new(
            handle,
            Id,
            DateTimeOffset.UnixEpoch.AddMinutes(Id),
            Text,
            [.. Pictures.Select((picture, index) => new PostMedia(MediaKind.Photo, picture, index))]);

        public static List<HeldOutPost> Read(string json)
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Array)
            {
                throw new JsonException("posts.json holds no array of posts");
            }

            var posts = new List<HeldOutPost>();
            var position = 0;
            foreach (var item in root.EnumerateArray())
            {
                position++;
                var id = item.TryGetProperty("id", out var idValue) && idValue.TryGetInt64(out var parsed) ? parsed : position;
                var text = item.TryGetProperty("text", out var textValue) && textValue.ValueKind == JsonValueKind.String ? textValue.GetString() : null;
                var pictures = item.TryGetProperty("pictures", out var pictureValue) && pictureValue.ValueKind == JsonValueKind.Array
                    ? pictureValue.EnumerateArray().Where(entry => entry.ValueKind == JsonValueKind.String).Select(entry => entry.GetString()!).ToList()
                    : [];

                posts.Add(new HeldOutPost(id, text, pictures));
            }

            return posts;
        }
    }

    /// <summary>The set's own posts, in the order the file lists them.</summary>
    private sealed class FolderSource(IReadOnlyList<ChannelPost> posts) : IChannelSource
    {
        public string Name => "held-out set";

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(handle, "held-out", string.Empty, [], null, null)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            ChannelReadState state,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            foreach (var post in posts)
            {
                yield return post;
                await Task.Yield();
            }
        }
    }

    /// <summary>A picture is a file in the set's folder; one that is not there comes back missing rather than fetched.</summary>
    private sealed class FolderFetcher(string directory) : IImageFetcher
    {
        public async Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken)
        {
            var path = Path.Combine(directory, url);
            return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false) : null;
        }
    }
}
