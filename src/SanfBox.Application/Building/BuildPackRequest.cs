using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Building;

public sealed record BuildPackRequest(ChannelHandle Channel, ChannelPostWindow Window, bool ReadPictures)
{
    /// <summary>Read the channel through the vision model, one request per group of posts.</summary>
    public bool UseVision { get; init; }

    public static BuildPackRequest LastYear(ChannelHandle channel, DateTimeOffset now) =>
        new(channel, ChannelPostWindow.LastYear(now), ReadPictures: true);
}
