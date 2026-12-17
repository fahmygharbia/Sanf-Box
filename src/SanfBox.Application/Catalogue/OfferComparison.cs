namespace SanfBox.Application.Catalogue;

/// <summary>
/// A comparison: the rows a person picked on the results screen, put side by side.
///
/// Two is the fewest rows that can be compared and four is as many as a comparison stays readable at, so the bound lives
/// here rather than in the screen: a request for twenty rows is answered with a sentence, not with a table nobody can read.
/// The selection is trimmed, blanks dropped and repeats collapsed, because comparing a row with itself is a mistake to
/// correct rather than a second column.
/// </summary>
public sealed record OfferComparison
{
    public const int MinRows = 2;
    public const int MaxRows = 4;

    public IReadOnlyList<string> OfferIds { get; init; } = [];

    /// <summary>The selection as it will be asked for: trimmed, no blanks, no repeats, in the order the person picked.</summary>
    public IReadOnlyList<string> Selection
    {
        get
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var selection = new List<string>(OfferIds.Count);
            foreach (var id in OfferIds)
            {
                if (string.IsNullOrWhiteSpace(id))
                {
                    continue;
                }

                var trimmed = id.Trim();
                if (seen.Add(trimmed))
                {
                    selection.Add(trimmed);
                }
            }

            return selection;
        }
    }

    public int Count => Selection.Count;

    public bool TooFew => Count < MinRows;

    public bool TooMany => Count > MaxRows;
}

/// <summary>
/// The rows that were found and the ids that were not. Missing is not an error and does not say why: an id belonging to
/// another account reads exactly like an id that never existed, so the answer cannot be used to learn what someone else has.
/// </summary>
public sealed record OfferComparisonResult(IReadOnlyList<OfferSearchRow> Rows, IReadOnlyList<string> Missing)
{
    public int Requested => Rows.Count + Missing.Count;
}
