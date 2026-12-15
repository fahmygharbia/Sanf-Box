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

    /// <summary>What actually read these rows: the model's name, or "local" for the built-in reader.</summary>
    public string Reader { get; init; } = "local";

    /// <summary>Why it went this way when it is not the obvious answer, in the reader's own words.</summary>
    public string? ReaderNote { get; init; }
}
