namespace SanfBox.Domain.Posts;

/// <summary>
/// What a channel actually published for one product: the pictures, and the post that describes them.
/// Some channels publish one post per product; others publish a run of picture-only posts and then one
/// post carrying the details for that run, so a post and a product are not the same thing.
/// </summary>
public sealed record PostGroup
{
    /// <summary>The pictures of the group, in the order the channel published them.</summary>
    public required IReadOnlyList<ChannelPost> PicturePosts { get; init; }

    /// <summary>The post that carries the details, when the channel published one after the pictures.</summary>
    public ChannelPost? Details { get; init; }

    /// <summary>Every picture the group has, including any carried by the details post itself.</summary>
    public int PictureCount => Photos.Count;

    /// <summary>True when a run of pictures is followed by a post that describes it.</summary>
    public bool HasDetails => Details is not null;

    /// <summary>Every picture in the group, in order, across all the posts that carried them.</summary>
    public IReadOnlyList<PostMedia> Photos =>
        [.. PicturePosts.SelectMany(post => post.Photos).Concat(Details?.Photos ?? [])];

    /// <summary>The text the details post carries, or null when the run was never described.</summary>
    public string? Text => Details?.Text;

    /// <summary>The post the row should point at: the details post, or the first picture when there is none.</summary>
    public ChannelPost Anchor => Details ?? PicturePosts[0];
}
