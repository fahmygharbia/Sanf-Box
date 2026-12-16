using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Building;

/// <summary>One row as the exception queue shows it: what it is, why it is there, and what a person already decided.</summary>
public sealed record QualityQueueEntry(
    string RowKey,
    int Position,
    string? Name,
    OfferValidation Validation,
    OperatorState? Operator,
    bool HistoryKnown);

/// <summary>
/// The queue a person works from: the rows of a built pack that the automated checks did not pass, each with its
/// reasons and with whatever was already decided about it. It is derived, never stored - the pack is the source of the
/// rows and the operator history is the source of the decisions - so a queue can never disagree with either.
///
/// The row key is the product's own link: it survives a rebuild, so a decision made about a row is still about that row
/// the next time the same source is built.
/// </summary>
public static class QualityQueue
{
    /// <summary>How many rows the queue carries. A person works a list; a wall of ten thousand is not a queue.</summary>
    public const int Limit = 200;

    public static string RowKeyOf(ProductEntry product)
    {
        ArgumentNullException.ThrowIfNull(product);
        return product.Permalink;
    }

    /// <summary>
    /// The rows that need a person, in pack order. A suppressed row is still listed - it is a decision somebody made, and
    /// hiding it would make the queue look as if the row never existed.
    /// </summary>
    public static IReadOnlyList<QualityQueueEntry> Of(SanfBoxDocument document, OperatorLookup? history = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        var report = PackQualityReport.Of(document);
        var entries = new List<QualityQueueEntry>();

        foreach (var row in report.Rows_)
        {
            var product = document.Products.FirstOrDefault(candidate => candidate.Position == row.Position);
            if (product is null)
            {
                // The report and the pack are built from the same document, so this cannot happen; if it ever does, a
                // row must not vanish from the queue because its product could not be found.
                continue;
            }

            var key = RowKeyOf(product);
            var state = history?.StateOf(key);
            var suppressed = state?.Suppressed == true;

            // A clean row is normally not in the queue, but a clean row somebody suppressed is: that is a decision to
            // see, and hiding it would make the queue look as if the row never existed.
            if (row.Clean && !suppressed)
            {
                continue;
            }

            var validation = OfferValidation.Of(row, suppressed: suppressed);

            entries.Add(new QualityQueueEntry(key, row.Position, row.Name, validation, state, history?.Known == true));

            if (entries.Count >= Limit)
            {
                break;
            }
        }

        return entries;
    }
}
