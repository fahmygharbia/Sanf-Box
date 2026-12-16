using SanfBox.Domain.Posts;

namespace SanfBox.Application.Building;

/// <summary>
/// How many of the pictures a supplier posted were not read, whatever the reason: cut by the request cap, or failed to
/// fetch, or skipped because the post they were on was not a product. The buyer gets one number, because one number is
/// what he can act on; the causes are counted separately where an engineer looks for them. Both readers go through this
/// one function, so the same posts cannot produce two different numbers depending on which reader ran.
/// </summary>
public static class PictureCoverage
{
    /// <summary>Distinct pictures offered, minus the pictures that were fetched and handed on.</summary>
    public static int NotRead(IReadOnlyList<ChannelPost> posts, IReadOnlyCollection<string> read)
    {
        ArgumentNullException.ThrowIfNull(posts);
        ArgumentNullException.ThrowIfNull(read);

        var offered = posts
            .SelectMany(post => post.Photos)
            .Select(photo => photo.Url)
            .Distinct(StringComparer.Ordinal)
            .Count();

        return Math.Max(0, offered - read.Count);
    }
}
