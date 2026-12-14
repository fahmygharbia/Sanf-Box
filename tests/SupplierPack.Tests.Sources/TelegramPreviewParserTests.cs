using SupplierPack.Domain.Channels;
using SupplierPack.Sources.Telegram;

namespace SupplierPack.Tests.Sources;

/// <summary>
/// Runs the parser over a page captured from the live channel on 14 December 2026, so the rules are
/// tested against what t.me actually served rather than against a shape invented here.
/// </summary>
public sealed class TelegramPreviewParserTests
{
    private static string Fixture()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "kidsworldstore-preview.html");
        Assert.True(File.Exists(path), "The captured preview page is missing: " + path);
        return File.ReadAllText(path);
    }

    [Fact]
    public void ReadsTheSupplierFromTheBio()
    {
        var identity = TelegramPreviewParser.ParseIdentity(Fixture(), new ChannelHandleFixture().Handle);

        Assert.Equal("مكتب عالم الاطفال للجملة - Kids World", identity.Title);
        Assert.Contains("01278706667", identity.About, StringComparison.Ordinal);
        Assert.Contains(identity.Contacts, contact => contact.Kind == ContactKind.Phone && contact.Value == "+201278706667");
        Assert.NotNull(identity.SubscriberCount);
        Assert.InRange(identity.SubscriberCount!.Value, 1000, 1_000_000);
    }

    [Fact]
    public void ReadsPostsWithTheirTextPicturesAndTime()
    {
        var posts = TelegramPreviewParser.ParsePosts(Fixture(), new ChannelHandleFixture().Handle);

        Assert.NotEmpty(posts);
        Assert.All(posts, post => Assert.True(post.Id > 0));
        Assert.All(posts, post => Assert.True(post.PublishedAt.Year >= 2025));
        Assert.Contains(posts, post => post.HasText && post.HasPhotos);
        Assert.Contains(posts, post => post.Photos.Any(photo => photo.Url.StartsWith("https://cdn", StringComparison.Ordinal)));
    }

    [Fact]
    public void SeesAPublicPreview()
    {
        Assert.True(TelegramPreviewParser.LooksLikePreview(Fixture()));
    }
}

internal sealed class ChannelHandleFixture
{
    public ChannelHandleFixture()
    {
        Assert.True(ChannelHandle.TryCreate("kidsworldstore", out var handle, out _));
        Handle = handle;
    }

    public ChannelHandle Handle { get; }
}
