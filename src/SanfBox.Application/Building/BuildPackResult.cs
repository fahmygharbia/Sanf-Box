using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Building;

public sealed record BuildPackResult(
    SanfBoxDocument Document,
    IReadOnlyDictionary<string, byte[]> Pictures)
{
    /// <summary>Every post the run read, in the order it read them, before any rule touched them.</summary>
    public IReadOnlyList<SanfBox.Domain.Posts.ChannelPost> Posts { get; init; } = [];

    /// <summary>The path this run actually took, which is not always the one that was asked for.</summary>
    public PackMode Mode { get; init; } = PackMode.Ocr;
}
