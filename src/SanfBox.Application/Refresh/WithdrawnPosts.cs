using System.Text.Json;

namespace SanfBox.Application.Refresh;

/// <summary>
/// What one stored reading says about itself: whether it claims the whole history, and which posts it holds. This is the
/// only thing the comparison below needs, and it is read from the payload rather than from a sentence beside it.
/// </summary>
public sealed record ChannelReadFact(bool ClaimsFullHistory, string Coverage, IReadOnlyList<string> PostIds)
{
    /// <summary>A read that stopped at a ceiling is not the end of a source, so it cannot establish that anything is gone.</summary>
    public bool IsComplete => ClaimsFullHistory && string.Equals(Coverage, "Complete", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Which posts a source no longer lists, established only by comparing two complete readings of the same source. The plan is
/// explicit that a partial crawl cannot establish deletion, so a reading that stopped at a ceiling produces no withdrawn set
/// at all - silence from a source we did not finish reading is not evidence that an item was removed.
/// </summary>
public static class WithdrawnPosts
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>The facts a stored reading carries, or null when the payload is not a reading this can read.</summary>
    public static ChannelReadFact? FactsOf(string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(payload);
            var root = document.RootElement;

            var claims = root.TryGetProperty("claimsFullHistory", out var claimsElement) && claimsElement.ValueKind == JsonValueKind.True;
            var coverage = root.TryGetProperty("coverage", out var coverageElement) && coverageElement.ValueKind == JsonValueKind.String
                ? coverageElement.GetString() ?? string.Empty
                : string.Empty;

            var ids = new List<string>();
            if (root.TryGetProperty("posts", out var posts) && posts.ValueKind == JsonValueKind.Array)
            {
                foreach (var post in posts.EnumerateArray())
                {
                    // The reading stores the source's own post id, which is a number for a channel; a string is accepted too so
                    // the parser does not depend on which kind of source wrote the payload.
                    if (!post.TryGetProperty("id", out var id))
                    {
                        continue;
                    }

                    var value = id.ValueKind switch
                    {
                        JsonValueKind.String => id.GetString(),
                        JsonValueKind.Number => id.GetRawText(),
                        _ => null,
                    };

                    if (!string.IsNullOrEmpty(value))
                    {
                        ids.Add(value);
                    }
                }
            }

            return new ChannelReadFact(claims, coverage, ids);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The posts the previous reading held and the fresh one does not. Empty unless both readings are complete: a source we
    /// did not finish reading cannot prove that anything was taken down.
    /// </summary>
    public static IReadOnlyList<string> Between(ChannelReadFact? previous, ChannelReadFact? fresh)
    {
        if (previous is null || fresh is null || !previous.IsComplete || !fresh.IsComplete)
        {
            return [];
        }

        var stillThere = fresh.PostIds.ToHashSet(StringComparer.Ordinal);
        return [.. previous.PostIds.Where(id => !stillThere.Contains(id)).Distinct(StringComparer.Ordinal)];
    }
}
