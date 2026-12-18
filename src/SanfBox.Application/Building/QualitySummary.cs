namespace SanfBox.Application.Building;

/// <summary>
/// The quality section of a built pack's summary: the counts, and the facts about every row - its key, its problems and
/// the status the automated checks gave it, clean rows included.
///
/// It deliberately carries no decision. What a person decided is applied when somebody asks for the queue, not when the
/// pack was built, because a decision made an hour later still has to show up. The cost of that choice is a larger
/// summary per pack, which is the trade recorded in the evidence file.
/// </summary>
public sealed record QualitySummary(
    int Rows,
    int Ready,
    int NeedsReview,
    int WithoutName,
    int WithoutPrice,
    int WithoutSku,
    int WithoutUnitsPerCarton,
    IReadOnlyList<QualitySummaryRow> AllRows,

    // What the reading covered, so a later comparison knows whether two summaries are about the same question. Absent on a
    // summary written before these were recorded, and absent means "cannot be compared" rather than "covers everything".
    DateTimeOffset? WindowFrom = null,
    DateTimeOffset? WindowTo = null,

    // True when the read that produced this pack stopped at a ceiling or lost a page. A partial read cannot prove that a row
    // disappeared, so a summary that says so compares with nothing.
    bool ReadRanOut = false)
{
    /// <summary>The name the summary carries its per-row facts under, so a reader of the cached JSON has one place to look.</summary>
    public const string RowsMember = "allRows";

    /// <summary>
    /// The summary of one built document. <paramref name="withdrawn"/> is the set of rows a later read no longer carries:
    /// they are kept in the summary and marked rejected, because a row that vanished is a fact somebody has to see, while the
    /// files the buyer gets leave them out.
    /// </summary>
    public static QualitySummary Of(SanfBox.Domain.Catalogue.SanfBoxDocument document, IReadOnlySet<string>? withdrawn = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        var gone = withdrawn ?? new HashSet<string>(StringComparer.Ordinal);
        var report = PackQualityReport.Of(document);
        var rows = new List<QualitySummaryRow>(document.Products.Count);

        foreach (var row in report.Rows_)
        {
            var product = document.Products.FirstOrDefault(candidate => candidate.Position == row.Position);
            if (product is null)
            {
                continue;
            }

            var validation = OfferValidation.Of(row, withdrawn: gone.Contains(QualityQueue.RowKeyOf(product)));

            rows.Add(new QualitySummaryRow(
                QualityQueue.RowKeyOf(product),
                row.Position,
                row.Name,
                validation.Status.ToString(),
                validation.Sentence,
                [.. validation.Reasons.Select(reason => reason.ToString())],
                product.Post.PublishedAt));
        }

        return new QualitySummary(
            report.Rows,
            report.Ready,
            report.NeedsReview,
            report.WithoutName,
            report.WithoutPrice,
            report.WithoutSku,
            report.WithoutUnitsPerCarton,
            rows,
            document.Window.From,
            document.Window.To,
            document.Coverage is { } coverage && !coverage.ClaimsFullHistory);
    }

    /// <summary>
    /// The summary back out of the JSON a cached pack stores, or null when it cannot be read: blank, unparseable, or written
    /// before the per-row facts existed. One reader for every caller, because two readers of the same JSON drifted apart once
    /// already - the queue read it case-insensitively while the store wrote it under the record's own names.
    /// </summary>
    public static QualitySummary? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        System.Text.Json.Nodes.JsonNode? node;
        try
        {
            node = System.Text.Json.Nodes.JsonNode.Parse(json);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }

        if (Member(node as System.Text.Json.Nodes.JsonObject, "quality") is not System.Text.Json.Nodes.JsonObject quality)
        {
            return null;
        }

        if (Member(quality, RowsMember) is not System.Text.Json.Nodes.JsonArray array)
        {
            return null;
        }

        var facts = new List<QualitySummaryRow>(array.Count);
        foreach (var item in array)
        {
            if (item is not System.Text.Json.Nodes.JsonObject row
                || Member(row, "rowKey")?.GetValue<string>() is not { Length: > 0 } rowKey)
            {
                // A pack whose rows cannot all be read contributes nothing: returning the rows that happen to parse would show
                // a partial queue as if it were the whole of that pack.
                return null;
            }

            facts.Add(new QualitySummaryRow(
                rowKey,
                Member(row, "position")?.GetValue<int>() ?? 0,
                Member(row, "name")?.GetValue<string>(),
                Member(row, "status")?.GetValue<string>() ?? "NeedsReview",
                Member(row, "sentence")?.GetValue<string>() ?? string.Empty,
                Member(row, "reasons") is System.Text.Json.Nodes.JsonArray reasons
                    ? [.. reasons.Select(reason => reason?.GetValue<string>() ?? string.Empty).Where(reason => reason.Length > 0)]
                    : [],
                PublishedAt(row)));
        }

        return new QualitySummary(
            Member(quality, "rows")?.GetValue<int>() ?? facts.Count,
            Member(quality, "ready")?.GetValue<int>() ?? 0,
            Member(quality, "needsReview")?.GetValue<int>() ?? 0,
            Member(quality, "withoutName")?.GetValue<int>() ?? 0,
            Member(quality, "withoutPrice")?.GetValue<int>() ?? 0,
            Member(quality, "withoutSku")?.GetValue<int>() ?? 0,
            Member(quality, "withoutUnitsPerCarton")?.GetValue<int>() ?? 0,
            facts,
            Moment(quality, "windowFrom"),
            Moment(quality, "windowTo"),
            Member(quality, "readRanOut")?.GetValue<bool>() ?? false);
    }

    private static DateTimeOffset? PublishedAt(System.Text.Json.Nodes.JsonObject row) => Moment(row, "publishedAt");

    private static DateTimeOffset? Moment(System.Text.Json.Nodes.JsonObject node, string name)
    {
        var value = Member(node, name);
        if (value is null)
        {
            return null;
        }

        try
        {
            return value.GetValue<DateTimeOffset>();
        }
        catch (Exception error) when (error is InvalidOperationException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// A property by name, ignoring case. The summary is serialized without a naming policy on the path that stores it and by
    /// the web defaults on the path that returns it, so the same key can arrive as "quality" or "Quality".
    /// </summary>
    private static System.Text.Json.Nodes.JsonNode? Member(System.Text.Json.Nodes.JsonObject? node, string name)
    {
        if (node is null)
        {
            return null;
        }

        foreach (var property in node)
        {
            if (string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }
}

/// <summary>
/// One row as the build found it: what it is, what was wrong with it, and the status the automated checks gave it. No
/// decision is stored here, because a decision is about the row and can arrive later.
/// </summary>
public sealed record QualitySummaryRow(
    string RowKey,
    int Position,
    string? Name,
    string Status,
    string Sentence,
    IReadOnlyList<string> Reasons,

    // When the post this row came from was published. A comparison needs it: a row missing from a later read is only
    // withdrawn if it would have been inside the window that read covered. Absent on a summary written before this was
    // recorded, and absent means the row cannot be compared.
    DateTimeOffset? PublishedAt = null);
