using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Building;

public sealed record BuildPackResult(
    SanfBoxDocument Document,
    IReadOnlyDictionary<string, byte[]> Pictures)
{
    /// <summary>Every post the run read, in the order it read them, before any rule touched them.</summary>
    public IReadOnlyList<SanfBox.Domain.Posts.ChannelPost> Posts { get; init; } = [];

    /// <summary>
    /// The rows a later read no longer carries: out of the files and the preview, still in the summary as rejected, because a
    /// row that vanished is a fact somebody has to see.
    /// </summary>
    public IReadOnlySet<string> Withdrawn { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The path this run actually took, which is not always the one that was asked for.</summary>
    public PackMode Mode { get; init; } = PackMode.Ocr;

    /// <summary>What actually read these rows: the model's name, or "local" for the built-in reader.</summary>
    public string Reader { get; init; } = "local";

    /// <summary>
    /// Why it went this way, as a code or one short Arabic sentence. This is the only one of the two that may
    /// be shown to a person or written into a file.
    /// </summary>
    public string? ReaderNote { get; init; }

    /// <summary>
    /// What the provider actually said - status codes, model names, quota messages. It goes to the log and
    /// nowhere else: a merchant reading a pack has no use for it and cannot act on it.
    /// </summary>
    public string? ReaderDiagnostics { get; init; }
}
