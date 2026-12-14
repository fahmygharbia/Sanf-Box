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
        CancellationToken cancellationToken);
}
