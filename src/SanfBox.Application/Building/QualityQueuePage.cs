using System.Text.Json.Nodes;

namespace SanfBox.Application.Building;

/// <summary>One row in the exception queue, with the pack it came from so a person can open it.</summary>
public sealed record QueueRow(
    string PackId,
    string? Source,
    DateTimeOffset BuiltAt,
    string RowKey,
    int Position,
    string? Name,
    string Status,
    string Sentence,
    IReadOnlyList<string> Reasons,
    bool? Suppressed,
    bool? Approved,
    IReadOnlyDictionary<string, string>? Corrections);

/// <summary>
/// The queue across packs. Each built pack carries its own list of rows that need a person, so the queue is assembled
/// from those lists rather than by rebuilding anything - and each row is then merged with whatever a person already
/// decided about it, by the row key that survives a rebuild.
///
/// A pack whose summary was written before the quality list existed simply contributes nothing: an older pack is not a
/// row in the queue, and pretending otherwise would mean rebuilding it to find out.
/// </summary>
public static class QualityQueuePage
{
    public const int Limit = 200;

    public static IReadOnlyList<QueueRow> Of(
        IEnumerable<(string PackId, string? Source, DateTimeOffset BuiltAt, string? SummaryJson)> packs,
        OperatorLookup? history = null,
        int limit = Limit)
    {
        ArgumentNullException.ThrowIfNull(packs);

        var rows = new List<QueueRow>();

        foreach (var pack in packs)
        {
            if (string.IsNullOrWhiteSpace(pack.SummaryJson))
            {
                continue;
            }

            JsonNode? node;
            try
            {
                node = JsonNode.Parse(pack.SummaryJson);
            }
            catch (System.Text.Json.JsonException)
            {
                // A summary that cannot be parsed is not a queue row; it is a pack with no readable quality list.
                continue;
            }

            if (Member(node as JsonObject, "quality") is not JsonObject quality || Member(quality, "queue") is not JsonArray queue)
            {
                continue;
            }

            foreach (var item in queue)
            {
                if (item is not JsonObject row || Member(row, "rowKey")?.GetValue<string>() is not { Length: > 0 } rowKey)
                {
                    continue;
                }

                var state = history?.StateOf(rowKey);
                var status = Member(row, "status")?.GetValue<string>() ?? "NeedsReview";

                // A row a person suppressed belongs in the queue as rejected: it is a decision to see, not a row to hide.
                if (string.Equals(status, "Valid", StringComparison.Ordinal) && state?.Suppressed != true)
                {
                    continue;
                }

                rows.Add(new QueueRow(
                    pack.PackId,
                    pack.Source,
                    pack.BuiltAt,
                    rowKey,
                    Member(row, "position")?.GetValue<int>() ?? 0,
                    Member(row, "name")?.GetValue<string>(),
                    state?.Suppressed == true ? "Rejected" : status,
                    Member(row, "sentence")?.GetValue<string>() ?? string.Empty,
                    Member(row, "reasons") is JsonArray reasons
                        ? [.. reasons.Select(reason => reason?.GetValue<string>() ?? string.Empty).Where(reason => reason.Length > 0)]
                        : [],
                    state?.Suppressed,
                    state?.Approved,
                    state?.Corrections));

                if (rows.Count >= limit)
                {
                    return rows;
                }
            }
        }

        return rows;
    }

    /// <summary>
    /// A property by name, ignoring case. The summary is serialized without a naming policy in one place and by the web
    /// defaults in another, so the same key can arrive as "quality" or "Quality"; a reader that only understood one of
    /// them would silently report an empty queue for half the packs.
    /// </summary>
    private static JsonNode? Member(JsonObject? node, string name)
    {
        if (node is null)
        {
            return null;
        }

        foreach (var pair in node)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return pair.Value;
            }
        }

        return null;
    }
}
