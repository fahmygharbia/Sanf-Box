namespace SupplierPack.Domain.Posts;

/// <summary>The bounded slice of history a run reads: a date floor, and a ceiling on posts.</summary>
public sealed record ChannelPostWindow(DateTimeOffset From, DateTimeOffset To, int MaxPosts)
{
    public const int DefaultMaxPosts = 20000;

    public static ChannelPostWindow LastDays(DateTimeOffset now, int days, int maxPosts = DefaultMaxPosts) =>
        new(now.AddDays(-days), now, maxPosts);

    public static ChannelPostWindow LastYear(DateTimeOffset now, int maxPosts = DefaultMaxPosts) =>
        LastDays(now, 365, maxPosts);

    public bool Contains(DateTimeOffset publishedAt) => publishedAt >= From && publishedAt <= To;
}
