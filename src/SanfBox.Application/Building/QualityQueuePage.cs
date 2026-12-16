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
/// The queue across packs, and how complete it is. A page that cannot see part of the queue has to say so: an answer that
/// silently drops a pack it could not read, or stops at a limit, looks exactly like a queue with nothing left in it, and
/// that is the false a person would act on.
/// </summary>
public sealed record QueuePage(
    IReadOnlyList<QueueRow> Rows,
    bool HistoryKnown,
    int UnreadablePacks,
    bool Truncated);

/// <summary>
/// The queue across packs, derived when it is asked for. Each built pack carries the facts about every row it produced -
/// clean rows included - so the decisions are applied at read time rather than frozen into the cache at build time: a row
/// suppressed an hour after the build still shows up, rejected, with the decision attached.
///
/// Three things are reported rather than hidden. A pack whose summary is missing, unparseable or written before the row
/// facts existed counts as unreadable, because it is part of the cache this page cannot see. A list that reached the limit
/// is truncated, because there is more queue than the page shows. And when the history could not be read, every row is
/// still listed with its decision unknown: dropping rows because we do not know whether they were suppressed would hide
/// exactly the rows a decision was made about.
/// </summary>
public static class QualityQueuePage
{
    public const int Limit = 200;

    public static QueuePage Of(
        IEnumerable<(string PackId, string? Source, DateTimeOffset BuiltAt, string? SummaryJson)> packs,
        OperatorLookup? history = null,
        int limit = Limit)
    {
        ArgumentNullException.ThrowIfNull(packs);

        var known = history?.Known == true;
        var rows = new List<QueueRow>();
        var unreadable = 0;
        var truncated = false;

        foreach (var pack in packs)
        {
            var facts = Read(pack.SummaryJson);

            if (facts is null)
            {
                unreadable++;
                continue;
            }

            foreach (var fact in facts)
            {
                var state = history?.StateOf(fact.RowKey);
                var suppressed = state?.Suppressed == true;

                // With no history, a row's decision is unknown, so nothing may be filtered out: any of these rows could
                // be one somebody suppressed. With a history, a clean row is out unless it was suppressed.
                if (known && !suppressed && string.Equals(fact.Status, "Valid", StringComparison.Ordinal))
                {
                    continue;
                }

                if (rows.Count >= limit)
                {
                    truncated = true;
                    break;
                }

                rows.Add(new QueueRow(
                    pack.PackId,
                    pack.Source,
                    pack.BuiltAt,
                    fact.RowKey,
                    fact.Position,
                    fact.Name,
                    suppressed ? "Rejected" : fact.Status,
                    fact.Sentence,
                    fact.Reasons,
                    state?.Suppressed,
                    state?.Approved,
                    state?.Corrections));
            }

            if (truncated)
            {
                break;
            }
        }

        return new QueuePage(rows, known, unreadable, truncated);
    }

    /// <summary>
    /// The row facts in one cached summary, or null when this pack cannot contribute to the queue: blank, unparseable, or
    /// written before the facts were carried.
    /// </summary>
    private static IReadOnlyList<QualitySummaryRow>? Read(string? summaryJson)
    {
        if (string.IsNullOrWhiteSpace(summaryJson))
        {
            return null;
        }

        JsonNode? node;
        try
        {
            node = JsonNode.Parse(summaryJson);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }

        if (Member(node as JsonObject, "quality") is not JsonObject quality)
        {
            return null;
        }

        if (Member(quality, QualitySummary.RowsMember) is not JsonArray array)
        {
            return null;
        }

        var facts = new List<QualitySummaryRow>(array.Count);

        foreach (var item in array)
        {
            if (item is not JsonObject row || Member(row, "rowKey")?.GetValue<string>() is not { Length: > 0 } rowKey)
            {
                // A pack whose rows cannot all be read contributes nothing. Returning the rows that happen to parse would
                // show a partial queue as if it were the whole of that pack, and the missing row could be exactly the one
                // somebody made a decision about.
                return null;
            }

            facts.Add(new QualitySummaryRow(
                rowKey,
                Member(row, "position")?.GetValue<int>() ?? 0,
                Member(row, "name")?.GetValue<string>(),
                Member(row, "status")?.GetValue<string>() ?? "NeedsReview",
                Member(row, "sentence")?.GetValue<string>() ?? string.Empty,
                Member(row, "reasons") is JsonArray reasons
                    ? [.. reasons.Select(reason => reason?.GetValue<string>() ?? string.Empty).Where(reason => reason.Length > 0)]
                    : []));
        }

        return facts;
    }

    /// <summary>
    /// A property by name, ignoring case. The summary is serialized without a naming policy on the path that stores it and
    /// by the web defaults on the path that returns it, so the same key can arrive as "quality" or "Quality"; a reader that
    /// understood one of them would report an empty queue for half the packs.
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
