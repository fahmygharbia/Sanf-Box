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
}
