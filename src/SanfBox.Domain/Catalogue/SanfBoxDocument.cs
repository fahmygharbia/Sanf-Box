using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Domain.Catalogue;

/// <summary>The pack itself: the cover's facts and one row per product.</summary>
public sealed record SanfBoxDocument(
    SupplierIdentity Supplier,
    IReadOnlyList<ProductEntry> Products,
    PackStats Stats,
    ChannelPostWindow Window,
    DateTimeOffset GeneratedAt,
    string Currency)
{
    /// <summary>Which path built these rows, so the cover can say it instead of leaving it to a guess.</summary>
    public PackMode Mode { get; init; } = PackMode.Ocr;

    /// <summary>
    /// How much of the source was read. A pack built from a capped or partial read says so on its face: a supplier's list
    /// presented as complete when half of it was read is a wrong answer dressed as a good one.
    /// </summary>
    public SanfBox.Domain.Sources.SourceNotice? Coverage { get; init; }

    /// <summary>
    /// Pictures a post offered that the reader did not look at, because one request carries a bounded number. Zero for
    /// a pack that read everything it was shown; a pack that left pictures out says so on its face.
    /// </summary>
    public int PicturesNotRead { get; init; }
}
