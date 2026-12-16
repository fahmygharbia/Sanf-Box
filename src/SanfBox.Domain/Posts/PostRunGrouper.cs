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
        ChannelPost? caption = null;

        foreach (var post in posts)
        {
            if (post.HasPhotos && !post.HasText)
            {
                run.Add(post);
                continue;
            }

            if (run.Count > 0)
            {
                // A caption written before its pictures describes them; a post that arrives after the run describes it
                // only when nothing came first. The caption that came first wins, because that is the one the supplier
                // wrote for these pictures.
                groups.Add(new PostGroup { PicturePosts = run, Details = caption ?? post });
                run = [];

                if (caption is not null)
                {
                    // This post now belongs to whatever comes next, not to the run it followed.
                    caption = IsCaption(post) ? post : null;
                    if (caption is null)
                    {
                        groups.Add(new PostGroup { PicturePosts = [], Details = post });
                    }
                }

                continue;
            }

            if (caption is not null)
            {
                groups.Add(new PostGroup { PicturePosts = [], Details = caption });
                caption = null;
            }

            if (IsCaption(post))
            {
                caption = post;
            }
            else
            {
                groups.Add(new PostGroup { PicturePosts = [], Details = post });
            }
        }

        if (run.Count > 0)
        {
            groups.Add(new PostGroup { PicturePosts = run, Details = caption });
        }
        else if (caption is not null)
        {
            groups.Add(new PostGroup { PicturePosts = [], Details = caption });
        }

        return groups;
    }

    /// <summary>
    /// True when a post can be the caption of the pictures that follow it. A greeting or a bare offer cannot: attaching
    /// one would let it decide the pictures' fate, and the pictures would be skipped with it instead of reaching a
    /// reviewer undescribed.
    /// </summary>
    private static bool IsCaption(ChannelPost post) =>
        post.HasText && SanfBox.Domain.Extraction.PostKindClassifier.Classify(post.Text) == SanfBox.Domain.Extraction.PostKind.Product;

    /// <summary>How many pictures each group holds, which is what a detail mapping would have to line up with.</summary>
    public static IReadOnlyList<int> PictureCounts(IReadOnlyList<PostGroup> groups)
    {
        ArgumentNullException.ThrowIfNull(groups);
        return [.. groups.Select(group => group.PictureCount)];
    }
}
