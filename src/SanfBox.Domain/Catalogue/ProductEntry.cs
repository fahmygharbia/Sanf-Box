using SanfBox.Domain.Extraction;
using SanfBox.Domain.Posts;

namespace SanfBox.Domain.Catalogue;

/// <summary>One catalogue row: a product, with every copy of it folded in.</summary>
public sealed record ProductEntry
{
    public required int Position { get; init; }

    public required ChannelPost Post { get; init; }

    public string? Name { get; init; }

    public string? Sku { get; init; }

    public int? Quantity { get; init; }

    public Money? UnitPrice { get; init; }

    public Money? CartonPrice { get; init; }

    public int? UnitsPerCarton { get; init; }

    public FieldSource NameSource { get; init; }

    public FieldSource UnitsPerCartonSource { get; init; }

    public string? ImageUrl { get; init; }

    public DataStatus Status { get; init; }

    /// <summary>Why the row has no name from the post's text, when it has none.</summary>
    public ProductNameVerdict? NameRejection { get; init; }

    /// <summary>How many posts showed this same product.</summary>
    public int RepostCount { get; init; }

    public IReadOnlyList<long> SourcePostIds { get; init; } = [];

    /// <summary>The sizes or colours this one product comes in, when the post lists them.</summary>
    public IReadOnlyList<string> Variants { get; init; } = [];

    /// <summary>The product's own page on the shop, when the row came from a website.</summary>
    public string? PermalinkOverride { get; init; }

    public string Permalink => PermalinkOverride ?? Post.Permalink;

    public DateTimeOffset PublishedAt => Post.PublishedAt;

    /// <summary>
    /// When Sanf Box read this row, which is not when the source published it and not when the file was built. A buyer looking at
    /// a price needs the date it was seen, and a pack that printed only the post's own date would answer a different question.
    /// Null for a row whose read time was not recorded, and the writers print an em dash rather than guess one.
    /// </summary>
    public DateTimeOffset? ObservedAt { get; init; }

    /// <summary>Which platform the row came from, so one pack can mix sources without changing columns.</summary>
    public string SourceLabel { get; init; } = "تلجرام";

    public string SourceText => PermalinkOverride is { } store
        ? SourceLabel + " " + store
        : SourceLabel + " " + Post.Channel.Value + "/" + Post.Id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>What the source says about stock. A channel publishes none, so this stays an em dash.</summary>
    public string AvailabilityText { get; init; } = "—";

    /// <summary>What the source calls the product's category. A channel publishes none.</summary>
    public string? Category { get; init; }
}
