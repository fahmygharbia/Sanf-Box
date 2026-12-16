using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Unit;

/// <summary>A run of picture-only posts belongs to the post that describes it, not to itself.</summary>
public sealed class PostRunGrouperTests
{
    private static ChannelHandle Handle() => ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();

    private static ChannelPost Pictures(long id, int photos) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), null,
            [.. Enumerable.Range(0, photos).Select(index => new PostMedia(MediaKind.Photo, $"https://cdn/{id}/{index}.jpg", index))]);

    private static ChannelPost Text(long id, string text) =>
        new(Handle(), id, DateTimeOffset.UnixEpoch.AddMinutes(id), text, []);

    [Fact]
    public void OnePostPerProductStaysOneGroupPerPost()
    {
        var groups = PostRunGrouper.Group([Pictures(1, 3), Text(2, "منتج أ"), Pictures(3, 2), Text(4, "منتج ب")]);

        Assert.Equal(2, groups.Count);
        Assert.All(groups, group => Assert.True(group.HasDetails));
        Assert.Equal([3, 2], PostRunGrouper.PictureCounts(groups));
        Assert.Equal("منتج أ", groups[0].Text);
    }

    [Fact]
    public void ARunOfPicturePostsBelongsToThePostAfterIt()
    {
        var groups = PostRunGrouper.Group([Pictures(1, 10), Pictures(2, 10), Pictures(3, 5), Text(4, "منتج واحد")]);

        var only = Assert.Single(groups);
        Assert.True(only.HasDetails);
        Assert.Equal(25, only.PictureCount);
        Assert.Equal(3, only.PicturePosts.Count);
        Assert.Equal(4, only.Anchor.Id);
    }

    [Fact]
    public void ACaptionBeforeThePicturesDescribesThem()
    {
        // The plan names a caption written before the pictures and one written after them as the same case. This is the
        // before case: the caption is held until the pictures arrive and then describes them.
        var groups = PostRunGrouper.Group([Text(1, "منتج"), Pictures(2, 4), Pictures(3, 6)]);

        var only = Assert.Single(groups);
        Assert.True(only.HasDetails);
        Assert.Equal(10, only.PictureCount);
        Assert.Equal("منتج", only.Text);
    }

    [Fact]
    public void AGreetingBeforeThePicturesIsNotTheirCaptionAndTheRunStaysUndescribed()
    {
        // A greeting must not decide the pictures' fate: it is not a caption, so the run keeps no details and reaches a
        // reviewer instead of being skipped along with the greeting.
        var groups = PostRunGrouper.Group([Text(1, "أهلاً بيكم في قناتنا"), Pictures(2, 4), Pictures(3, 6)]);

        Assert.Equal(2, groups.Count);
        Assert.False(groups[1].HasDetails);
        Assert.Equal(10, groups[1].PictureCount);
        Assert.Null(groups[1].Text);
        Assert.Equal(2, groups[1].Anchor.Id);
    }

    [Fact]
    public void APostWithItsOwnPicturesKeepsThemAfterTheRun()
    {
        var withPhoto = new ChannelPost(Handle(), 4, DateTimeOffset.UnixEpoch.AddMinutes(4), "منتج",
            [new PostMedia(MediaKind.Photo, "https://cdn/4/0.jpg", 0)]);
        var groups = PostRunGrouper.Group([Pictures(1, 2), withPhoto]);

        var only = Assert.Single(groups);
        Assert.Equal(3, only.PictureCount);
        Assert.Equal(4, only.Anchor.Id);
    }

    [Fact]
    public void AnEmptyChannelGroupsIntoNothing()
    {
        Assert.Empty(PostRunGrouper.Group([]));
    }
}
