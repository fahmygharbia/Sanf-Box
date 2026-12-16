namespace SanfBox.Application.Building;

/// <summary>
/// Precision and recall over one fixed set, counted so that the numbers can only go the way the data says.
///
/// Two rules make it honest, and both were wrong before this type existed. Every row the reader produced counts in the
/// precision denominator, whatever its name: a row with no name is still a row that came out, and dropping it before the
/// count is how a benchmark reports a perfect score over the rows it happened to be able to name. And a match is
/// consumed: one produced row satisfies one expected product, so a duplicate cannot stand in for a missing item.
/// </summary>
public sealed record BenchmarkScore(int Produced, int Matched, int Expected)
{
    /// <summary>Of the rows produced, the share that were products the set says exist. No rows produced is zero, not one.</summary>
    public double Precision => Produced == 0 ? 0d : (double)Matched / Produced;

    /// <summary>Of the products the set says exist, the share the build found. Nothing expected is zero, not one.</summary>
    public double Recall => Expected == 0 ? 0d : (double)Matched / Expected;

    /// <summary>
    /// Scores what the build produced against what the set says exists. Names are compared after trimming and
    /// ordinally: the set and the build have to agree on the name, because a row with the right product and the wrong
    /// name is a row a buyer cannot use.
    /// </summary>
    public static BenchmarkScore Of(IEnumerable<string?> produced, IEnumerable<string> expected)
    {
        ArgumentNullException.ThrowIfNull(produced);
        ArgumentNullException.ThrowIfNull(expected);

        var wanted = expected.Select(name => name.Trim()).Where(name => name.Length > 0).ToList();
        var claimed = new bool[wanted.Count];

        var rows = 0;
        var matched = 0;

        foreach (var name in produced)
        {
            // Counted first, matched second: a blank name is a produced row and takes its place in the denominator.
            rows++;

            var trimmed = name?.Trim();
            if (string.IsNullOrEmpty(trimmed))
            {
                continue;
            }

            for (var index = 0; index < wanted.Count; index++)
            {
                if (!claimed[index] && string.Equals(wanted[index], trimmed, StringComparison.Ordinal))
                {
                    claimed[index] = true;
                    matched++;
                    break;
                }
            }
        }

        return new BenchmarkScore(rows, matched, wanted.Count);
    }
}
