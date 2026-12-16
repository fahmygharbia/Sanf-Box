namespace SanfBox.Domain.Sources;

/// <summary>
/// Where a channel read leaves its notice. A channel is read as a stream of posts, so the reason the stream ended is
/// only known once it has ended: the caller creates this, enumerates, and then asks it how much was actually read. A read
/// that never set a notice leaves it null, which is the honest answer for a stream nobody finished.
/// </summary>
public sealed class ChannelReadState
{
    public SourceNotice? Notice { get; set; }
}
