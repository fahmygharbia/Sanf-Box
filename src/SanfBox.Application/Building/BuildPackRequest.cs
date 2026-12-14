using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Building;

public sealed record BuildPackRequest(ChannelHandle Channel, ChannelPostWindow Window, bool ReadPictures)
{
    public static BuildPackRequest LastYear(ChannelHandle channel, DateTimeOffset now) =>
        new(channel, ChannelPostWindow.LastYear(now), ReadPictures: true);
}
