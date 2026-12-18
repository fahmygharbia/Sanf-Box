using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Building;

/// <summary>
/// The rows a later read no longer carries. `OfferValidation` has taken a <c>withdrawn</c> input since it was written and
/// nothing has ever supplied one, so a post the supplier deleted was never noticed and its price could still be sold. This is
/// the missing half: a fresh read of a source, held against the summary of the previous one.
///
/// Three things decide whether a row can be called withdrawn, and all three are the reason this is not a set difference:
///
/// - **The window.** A row absent from a seven-day read that was in a thirty-day read has not been withdrawn; it was not asked
///   for. The comparison only counts a row the current window would have covered, which is why the previous summary records when
///   each row was published and what its own window was.
/// - **The completeness of the read.** A capped or partial read cannot prove absence, only that it stopped. A summary that says
///   its read ran out, or a current read that did, compares with nothing.
/// - **The age of the summary.** A summary written before rows carried their date, or before the window was recorded, cannot
///   answer the question at all, and an unanswerable question is not a "yes".
/// </summary>
public static class WithdrawnRows
{
    private static readonly IReadOnlySet<string> None = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// The rows the previous summary carries that this document does not, limited to the rows the current window covers.
    /// Answers nothing when either read was partial or the previous summary cannot be compared.
    /// </summary>
    public static IReadOnlySet<string> Between(string? previousSummaryJson, SanfBoxDocument current)
    {
        ArgumentNullException.ThrowIfNull(current);

        // A read that stopped at a ceiling cannot say a row is gone: it can only say it did not get that far.
        if (current.Coverage is { } coverage && !coverage.ClaimsFullHistory)
        {
            return None;
        }

        var previous = QualitySummary.Read(previousSummaryJson);
        if (previous is null || previous.WindowFrom is null || previous.WindowTo is null || previous.ReadRanOut)
        {
            return None;
        }

        var present = current.Products.Select(QualityQueue.RowKeyOf).ToHashSet(StringComparer.Ordinal);
        var withdrawn = new HashSet<string>(StringComparer.Ordinal);

        foreach (var row in previous.AllRows)
        {
            // No date on the row means the summary predates the comparison: it cannot say whether the row belonged in this
            // window, so it says nothing rather than guessing.
            if (row.PublishedAt is not { } published || !current.Window.Contains(published))
            {
                continue;
            }

            if (!present.Contains(row.RowKey))
            {
                withdrawn.Add(row.RowKey);
            }
        }

        return withdrawn;
    }

    /// <summary>
    /// The document without the withdrawn rows - what the files and the preview are written from. The counts on the face of
    /// the pack are recounted rather than left saying how many rows there would have been: a cover that promises a number the
    /// file does not carry is the sort of thing a buyer checks.
    /// </summary>
    public static SanfBoxDocument Without(SanfBoxDocument document, IReadOnlySet<string> withdrawn)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(withdrawn);

        if (withdrawn.Count == 0)
        {
            return document;
        }

        var kept = document.Products
            .Where(product => !withdrawn.Contains(QualityQueue.RowKeyOf(product)))
            .ToList();

        return document with
        {
            Products = kept,
            Stats = document.Stats with { Products = kept.Count },
        };
    }
}
