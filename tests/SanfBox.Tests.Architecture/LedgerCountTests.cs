using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// The ledger's summary line and its rows are one record, and an independent read of the file found them disagreeing: one table said
/// one row was done, the acceptance rows said seven, and the summary at the bottom said five. A reader believes whichever part they
/// land on, so three counts in one file is three answers.
///
/// The acceptance rows are the authority. This counts them and compares every count the summary line states, so the summary can only
/// be right or fail the build - it cannot drift by being edited from memory. The initial-state table is history and is not counted:
/// it says of itself that its states are what they were at the time.
/// </summary>
public sealed class LedgerCountTests
{
    private static readonly Regex Row = new(
        @"^\|\s*(?<id>SP-\d{3})\s*\|\s*(?<state>[A-Z_ ]+?)\s*\|",
        RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex Summary = new(
        @"Pilot engineering complete:\s*(?<done>\d+)/15 DONE_OUR_SIDE\s*\((?<doneIds>[^)]*)\),\s*(?<closed>\d+)/15 CLOSED\.",
        RegexOptions.Compiled);

    [Fact]
    public void TheSummaryLineCountsTheAcceptanceRows()
    {
        var ledger = File.ReadAllText(Path.Combine(RepositoryRoot(), "docs", "commercial", "PILOT-EXECUTION.md"));

        // The acceptance ledger is the later table, so the last row for an id is the current state of that milestone.
        var states = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match row in Row.Matches(ledger))
        {
            states[row.Groups["id"].Value] = row.Groups["state"].Value;
        }

        Assert.Equal(15, states.Count);

        var summary = Summary.Match(ledger);
        Assert.True(summary.Success, "the ledger's summary line could not be found, so this check proved nothing");

        var done = states.Where(pair => pair.Value == "DONE_OUR_SIDE").Select(pair => pair.Key).OrderBy(id => id, StringComparer.Ordinal).ToList();
        var closed = states.Count(pair => pair.Value == "CLOSED");

        Assert.True(
            int.TryParse(summary.Groups["done"].Value, out var claimedDone) && claimedDone == done.Count,
            $"the summary says {summary.Groups["done"].Value} rows are DONE_OUR_SIDE; the acceptance rows say {done.Count}");

        var named = summary.Groups["doneIds"].Value
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            named.SequenceEqual(done),
            "the summary names a different set of done rows than the acceptance rows: " + string.Join(", ", named)
                + " against " + string.Join(", ", done));

        Assert.True(
            int.TryParse(summary.Groups["closed"].Value, out var claimedClosed) && claimedClosed == closed,
            $"the summary says {summary.Groups["closed"].Value} rows are CLOSED; the acceptance rows say {closed}");

        // And the other three states, so a row that moved from PARTIAL to IN PROGRESS cannot leave the line stale.
        foreach (var state in new[] { "PARTIAL", "IN PROGRESS", "NOT_STARTED" })
        {
            var count = states.Count(pair => pair.Value == state);
            Assert.True(
                Regex.IsMatch(ledger, $@"\b{count}\s+{state}\b"),
                $"the summary does not state {count} {state}, which is what the acceptance rows count");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SanfBox.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("SanfBox.slnx not found above the test output.");
    }
}
