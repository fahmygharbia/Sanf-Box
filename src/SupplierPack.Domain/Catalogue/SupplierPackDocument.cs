using SupplierPack.Domain.Channels;
using SupplierPack.Domain.Posts;

namespace SupplierPack.Domain.Catalogue;

/// <summary>The pack itself: the cover's facts and one row per product.</summary>
public sealed record SupplierPackDocument(
    SupplierIdentity Supplier,
    IReadOnlyList<ProductEntry> Products,
    PackStats Stats,
    ChannelPostWindow Window,
    DateTimeOffset GeneratedAt,
    string Currency);
