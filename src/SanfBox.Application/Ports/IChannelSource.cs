using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Ports;

/// <summary>One platform a supplier publishes on. Telegram's public preview is the first one.</summary>
public interface IChannelSource
{
    string Name { get; }

    Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken);

    IAsyncEnumerable<ChannelPost> ReadPostsAsync(
        ChannelHandle handle,
        ChannelPostWindow window,
        CancellationToken cancellationToken) =>
        ReadPostsAsync(handle, window, new SanfBox.Domain.Sources.ChannelReadState(), cancellationToken);

    /// <summary>
    /// The same read, leaving in <paramref name="state"/> how much of the channel was actually covered: complete only
    /// when the channel ran out, capped when a ceiling stopped it, partial when a page failed after earlier ones.
    /// </summary>
    IAsyncEnumerable<ChannelPost> ReadPostsAsync(
        ChannelHandle handle,
        ChannelPostWindow window,
        SanfBox.Domain.Sources.ChannelReadState state,
        CancellationToken cancellationToken);
}
