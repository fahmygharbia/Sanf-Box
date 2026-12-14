using SanfBox.Domain.Extraction;
using SanfBox.Domain.Posts;

namespace SanfBox.Domain.Catalogue;

/// <summary>What one post offers towards a catalogue row, before duplicates are collapsed.</summary>
public sealed record ProductCandidate
{
    public required ChannelPost Post { get; init; }

    public string? Name { get; init; }

    public string? Sku { get; init; }

    public int? Quantity { get; init; }

    public Money? UnitPrice { get; init; }

    public Money? CartonPrice { get; init; }

    public int? UnitsPerCarton { get; init; }

    public FieldSource NameSource { get; init; }

    public FieldSource SkuSource { get; init; }

    public FieldSource UnitsPerCartonSource { get; init; }

    /// <summary>The first picture in the post, the one a catalogue shows.</summary>
    public string? ImageUrl { get; init; }

    public IReadOnlyList<string> ImageUrls { get; init; } = [];

    public string? ImageContentHash { get; init; }

    public ulong? PerceptualHash { get; init; }

    public string? ImageText { get; init; }

    /// <summary>A name was read off the picture and refused as implausible. The row goes to a person.</summary>
    public bool PictureNameRejected { get; init; }

    /// <summary>The post's own text offered no name: the line it had was a price, a notice or scraps.</summary>
    public ProductNameVerdict? TextNameRejection { get; init; }

    /// <summary>The line the text offered, kept as evidence for whoever reviews the row.</summary>
    public string? TextNameRejectedSample { get; init; }

    public long PostId => Post.Id;

    public DateTimeOffset PublishedAt => Post.PublishedAt;

    public string Permalink => Post.Permalink;

    public DataStatus Status => NameSource switch
    {
        FieldSource.Image or FieldSource.Vision => DataStatus.ImageRead,
        FieldSource.Text => DataStatus.Text,
        _ => PictureNameRejected || TextNameRejection is not null
            ? DataStatus.NeedsReview
            : Post.HasText && !string.IsNullOrWhiteSpace(Name) ? DataStatus.Text : DataStatus.ImageOnly,
    };

    /// <summary>How complete the row is, used to choose which copy of a repeated product to keep.</summary>
    public int Completeness =>
        (Name is null ? 0 : 4)
        + (UnitPrice is null ? 0 : 4)
        + (CartonPrice is null ? 0 : 2)
        + (UnitsPerCarton is null ? 0 : 2)
        + (Sku is null ? 0 : 1)
        + (ImageUrl is null ? 0 : 1);
}
