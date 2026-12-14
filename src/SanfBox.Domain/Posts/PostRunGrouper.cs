namespace SanfBox.Domain.Posts;

/// <summary>
/// Groups a channel's posts into products without guessing what a picture means. A run of consecutive
/// picture-only posts is held together, and the next post that carries text is attached to that run as
/// its details. A run with no text after it stays a group of its own, undescribed, so a reviewer can see
/// it rather than having a product invented for it.
/// </summary>
public static class PostRunGrouper
{
    /// <summary>Groups posts given oldest first, which is the order a channel publishes in.</summary>
    public static IReadOnlyList<PostGroup> Group(IReadOnlyList<ChannelPost> posts)
    {
        ArgumentNullException.ThrowIfNull(posts);

        var groups = new List<PostGroup>();
        var run = new List<ChannelPost>();

        foreach (var post in posts)
        {
            var isPicturesOnly = post.HasPhotos && !post.HasText;
            if (isPicturesOnly)
            {
                run.Add(post);
                continue;
            }

            groups.Add(new PostGroup { PicturePosts = run, Details = post });
            run = [];
        }

        if (run.Count > 0)
        {
            groups.Add(new PostGroup { PicturePosts = run });
        }

        return groups;
    }

    /// <summary>How many pictures each group holds, which is what a detail mapping would have to line up with.</summary>
    public static IReadOnlyList<int> PictureCounts(IReadOnlyList<PostGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return [.. groups.Select(group => group.PictureCount)];
    }
}
