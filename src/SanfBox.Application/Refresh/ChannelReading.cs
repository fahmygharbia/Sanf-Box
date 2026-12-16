using System.Text.Json;
using SanfBox.Application.Ports;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Application.Refresh;

/// <summary>
/// Reads one channel and answers what it holds as a structured payload - the posts themselves, not a built pack. That is the
/// observation the cache is for: the source's own text, its date, its pictures. Building rows from it is a separate step,
/// so a cached reading stays useful when the building rules change.
///
/// It reports the coverage as well as the posts: a read that stopped at a ceiling is not the same fact as a channel that
/// ended, and a cache entry that hid the difference would let a partial read look complete.
/// </summary>
public sealed class ChannelReading
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    private readonly IChannelSource _source;

    internal ChannelReading(IChannelSource source)
    {
        _source = source;
    }

    /// <summary>The channel's posts within the window, as JSON, with the read's coverage recorded beside them.</summary>
    public async Task<string> ReadAsync(ChannelHandle handle, ChannelPostWindow window, CancellationToken cancellationToken)
    {
        var state = new ChannelReadState();
        var posts = new List<ReadPost>();

        await foreach (var post in _source.ReadPostsAsync(handle, window, state, cancellationToken).ConfigureAwait(false))
        {
            posts.Add(new ReadPost(
                post.Id,
                post.PublishedAt,
                post.Text,
                [.. post.Media.Select(media => new ReadMedia(media.Kind.ToString(), media.Url, media.Index))]));
        }

        // The coverage comes from the read's own notice, not from a sentence this class invents: a channel that ran out and
        // one stopped at a ceiling are different facts, and the payload has to keep them apart.
        var notice = state.Notice;

        return JsonSerializer.Serialize(
            new ChannelReadingPayload(
                handle.Value,
                _source.Name,
                notice?.Completeness.ToString() ?? "Unknown",
                notice?.StoppedBecause.ToString() ?? "Unknown",
                notice?.ClaimsFullHistory ?? false,
                posts),
            Options);
    }

    /// <summary>One post as it was read. The fields are the source's own; nothing here interprets them.</summary>
    private sealed record ReadPost(long Id, DateTimeOffset PublishedAt, string? Text, IReadOnlyList<ReadMedia> Media);

    private sealed record ReadMedia(string Kind, string Url, int Index);

    private sealed record ChannelReadingPayload(
        string Channel,
        string Source,
        string Coverage,
        string StoppedBecause,
        bool ClaimsFullHistory,
        IReadOnlyList<ReadPost> Posts);
}
