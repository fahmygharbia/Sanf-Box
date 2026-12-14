using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Building;

public sealed record BuildPackResult(
    SanfBoxDocument Document,
    IReadOnlyDictionary<string, byte[]> Pictures)
{
    /// <summary>Every post the run read, in the order it read them, before any rule touched them.</summary>
    public IReadOnlyList<SanfBox.Domain.Posts.ChannelPost> Posts { get; init; } = [];
}
