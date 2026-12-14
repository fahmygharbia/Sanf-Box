using SupplierPack.Domain.Channels;
using SupplierPack.Domain.Posts;

namespace SupplierPack.Application.Building;

public sealed record BuildPackRequest(ChannelHandle Channel, ChannelPostWindow Window, bool ReadPictures)
{
    public static BuildPackRequest LastYear(ChannelHandle channel, DateTimeOffset now) =>
        new(channel, ChannelPostWindow.LastYear(now), ReadPictures: true);
}
