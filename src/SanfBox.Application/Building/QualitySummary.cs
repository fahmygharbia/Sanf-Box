namespace SanfBox.Application.Building;

/// <summary>
/// The quality section of a built pack's summary: the counts, and the rows that need a person with whatever was already
/// decided about them. <see cref="HistoryKnown"/> is part of the answer rather than an implementation detail - a screen
/// that shows an empty decision list because the history could not be read is telling a person nothing needs them.
/// </summary>
public sealed record QualitySummary(
    int Rows,
    int Ready,
    int NeedsReview,
    int WithoutName,
    int WithoutPrice,
    int WithoutSku,
    int WithoutUnitsPerCarton,
    bool HistoryKnown,
    IReadOnlyList<QualitySummaryRow> Queue)
{
    public static QualitySummary Of(SanfBox.Domain.Catalogue.SanfBoxDocument document, OperatorLookup? history = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        var report = PackQualityReport.Of(document);

        return new QualitySummary(
            report.Rows,
            report.Ready,
            report.NeedsReview,
            report.WithoutName,
            report.WithoutPrice,
            report.WithoutSku,
            report.WithoutUnitsPerCarton,
            history?.Known == true,
            [.. QualityQueue.Of(document, history).Select(entry => new QualitySummaryRow(
                entry.RowKey,
                entry.Position,
                entry.Name,
                entry.Validation.Status.ToString(),
                entry.Validation.Sentence,
                [.. entry.Validation.Reasons.Select(reason => reason.ToString())],
                entry.HistoryKnown ? entry.Operator?.Suppressed == true : null,
                entry.HistoryKnown ? entry.Operator?.Approved == true : null,
                entry.HistoryKnown ? entry.Operator?.Corrections : null))]);
    }
}

/// <summary>
/// One queued row as the pack carries it. The three decision fields are null when the history was not established, which
/// is a third answer between "yes" and "no" and the only honest one there.
/// </summary>
public sealed record QualitySummaryRow(
    string RowKey,
    int Position,
    string? Name,
    string Status,
    string Sentence,
    IReadOnlyList<string> Reasons,
    bool? Suppressed,
    bool? Approved,
    IReadOnlyDictionary<string, string>? Corrections);
