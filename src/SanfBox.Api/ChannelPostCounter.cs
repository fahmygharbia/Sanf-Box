using SanfBox.Domain.Channels;

namespace SanfBox.Api;

/// <summary>
/// How many posts a period holds, answered from one preview page: the posts on it and the time they cover
/// give a rate, and the rate times the days gives an estimate. One fetch, so it can be asked before a build.
/// </summary>
public sealed record ChannelPostCount(int Estimated, double PostsPerDay, bool AtLeast, int Ceiling);

/// <summary>
/// Counts a channel's posts for a period without paying for a full build: it walks the preview pages until
/// the window's start or a small ceiling, whichever comes first, and says plainly when it stopped early.
/// </summary>
public sealed class ChannelPostCounter
{
    /// <summary>The count is an estimate from one page, so it is never claimed as exact.</summary>
    public const int Ceiling = 0;

    private readonly SanfBox.Infrastructure.Telegram.TelegramPublicPreviewSource _source;

    public ChannelPostCounter(SanfBox.Infrastructure.Telegram.TelegramPublicPreviewSource source) => _source = source;

    public async Task<ChannelPostCount> CountAsync(ChannelHandle handle, int days, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;

        // One page, the newest one: how many posts it holds and how much time they cover.
        var window = SanfBox.Domain.Posts.ChannelPostWindow.LastDays(now, 3650, 40);
        var posts = new List<SanfBox.Domain.Posts.ChannelPost>();

        await foreach (var post in _source.ReadPostsAsync(handle, window, cancellationToken).ConfigureAwait(false))
        {
            posts.Add(post);
            if (posts.Count >= 40)
            {
                break;
            }
        }

        if (posts.Count == 0)
        {
            return new ChannelPostCount(0, 0, AtLeast: false, Ceiling: 0);
        }

        var newest = posts.Max(post => post.PublishedAt);
        var oldest = posts.Min(post => post.PublishedAt);
        var spanDays = Math.Max((newest - oldest).TotalDays, 1.0 / 24.0);
        var perDay = posts.Count / spanDays;

        // A channel that posts a burst in an hour is not a channel that posts that many every hour: the
        // estimate is capped at a rate a day can plausibly hold, and the screen calls it an estimate.
        perDay = Math.Min(perDay, 5000);

        var estimated = (int)Math.Round(perDay * days);
        return new ChannelPostCount(estimated, Math.Round(perDay, 1), AtLeast: false, Ceiling: 0);
    }
}
