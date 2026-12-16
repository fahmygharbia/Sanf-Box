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
    IReadOnlyList<QualitySummaryRow> AllRows)
{
    /// <summary>The name the summary carries its per-row facts under, so a reader of the cached JSON has one place to look.</summary>
    public const string RowsMember = "allRows";

    public static QualitySummary Of(SanfBox.Domain.Catalogue.SanfBoxDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var report = PackQualityReport.Of(document);
        var rows = new List<QualitySummaryRow>(document.Products.Count);

        foreach (var row in report.Rows_)
        {
            var product = document.Products.FirstOrDefault(candidate => candidate.Position == row.Position);
            if (product is null)
            {
                continue;
            }

            var validation = OfferValidation.Of(row);

            rows.Add(new QualitySummaryRow(
                QualityQueue.RowKeyOf(product),
                row.Position,
                row.Name,
                validation.Status.ToString(),
                validation.Sentence,
                [.. validation.Reasons.Select(reason => reason.ToString())]));
        }

        return new QualitySummary(
            report.Rows,
            report.Ready,
            report.NeedsReview,
            report.WithoutName,
            report.WithoutPrice,
            report.WithoutSku,
            report.WithoutUnitsPerCarton,
            rows);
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
    IReadOnlyList<string> Reasons);
