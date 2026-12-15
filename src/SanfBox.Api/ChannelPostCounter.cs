using SanfBox.Domain.Channels;

namespace SanfBox.Api;

/// <summary>How many posts a period holds, answered cheaply: it stops counting at a ceiling rather than reading a year.</summary>
public sealed record ChannelPostCount(int Count, bool AtLeast, int Ceiling);

/// <summary>
/// Counts a channel's posts for a period without paying for a full build: it walks the preview pages until
/// the window's start or a small ceiling, whichever comes first, and says plainly when it stopped early.
/// </summary>
public sealed class ChannelPostCounter
{
    /// <summary>The most posts it will count before answering "at least this many".</summary>
    public const int Ceiling = 100;

    private readonly SanfBox.Infrastructure.Telegram.TelegramPublicPreviewSource _source;

    public ChannelPostCounter(SanfBox.Infrastructure.Telegram.TelegramPublicPreviewSource source) => _source = source;

    public async Task<ChannelPostCount> CountAsync(ChannelHandle handle, int days, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var window = SanfBox.Domain.Posts.ChannelPostWindow.LastDays(now, days, Ceiling);
        var counted = 0;

        await foreach (var _ in _source.ReadPostsAsync(handle, window, cancellationToken).ConfigureAwait(false))
        {
            counted++;
            if (counted >= Ceiling)
            {
                return new ChannelPostCount(counted, AtLeast: true, Ceiling);
            }
        }

        return new ChannelPostCount(counted, AtLeast: false, Ceiling);
    }
}
