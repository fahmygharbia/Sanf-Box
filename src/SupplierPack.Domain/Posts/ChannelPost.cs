using SupplierPack.Domain.Channels;

namespace SupplierPack.Domain.Posts;

/// <summary>One published post, as the public preview renders it.</summary>
public sealed record ChannelPost(
    ChannelHandle Channel,
    long Id,
    DateTimeOffset PublishedAt,
    string? Text,
    IReadOnlyList<PostMedia> Media)
{
    public string Permalink => "https://t.me/" + Channel.Value + "/" + Id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public IReadOnlyList<PostMedia> Photos => [.. Media.Where(media => media.Kind == MediaKind.Photo)];

    public bool HasText => !string.IsNullOrWhiteSpace(Text);

    public bool HasPhotos => Media.Any(media => media.Kind == MediaKind.Photo);
}
