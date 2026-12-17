using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Building;

public sealed record BuildPackRequest(ChannelHandle Channel, ChannelPostWindow Window, bool ReadPictures)
{
    /// <summary>Which path builds the rows: local OCR, or the chosen model reading each group.</summary>
    public PackMode Mode { get; init; } = PackMode.Ocr;

    /// <summary>
    /// The account this build belongs to, so its pictures can be looked up in what that account already keeps instead of being
    /// pulled from the provider again. Null when nothing says who is building, and then every picture is fetched as before.
    /// </summary>
    public string? AccountId { get; init; }

    public static BuildPackRequest LastYear(ChannelHandle channel, DateTimeOffset now) =>
        new(channel, ChannelPostWindow.LastYear(now), ReadPictures: true);
}
