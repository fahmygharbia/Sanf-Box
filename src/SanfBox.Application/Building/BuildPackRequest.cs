using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Building;

public sealed record BuildPackRequest(ChannelHandle Channel, ChannelPostWindow Window, bool ReadPictures)
{
    /// <summary>Which path builds the rows: local OCR, or the chosen model reading each group.</summary>
    public PackMode Mode { get; init; } = PackMode.Ocr;

    public static BuildPackRequest LastYear(ChannelHandle channel, DateTimeOffset now) =>
        new(channel, ChannelPostWindow.LastYear(now), ReadPictures: true);
}
