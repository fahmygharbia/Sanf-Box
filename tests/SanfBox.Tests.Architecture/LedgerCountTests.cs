using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// The ledger's summary line and its rows are one record, and an independent read of the file found them disagreeing: one table said
/// one row was done, the acceptance rows said seven, and the summary at the bottom said five. A reader believes whichever part they
/// land on, so three counts in one file is three answers.
///
/// The acceptance rows are the authority. This counts them and compares every count the summary line states. Every count is read from
/// that line by position - the first version looked for "N PARTIAL" anywhere in the file, which passed only because no other section
/// happens to mention it, and would have gone on passing with a stale summary as soon as one did. A guard satisfied by the wrong text
/// is worse than no guard.
/// </summary>
public sealed class LedgerCountTests
{
    private static readonly Regex Row = new(
        @"^\|\s*(?<id>SP-\d{3})\s*\|\s*(?<state>[A-Z_ ]+?)\s*\|",
        RegexOptions.Compiled | RegexOptions.Multiline);

    /// <summary>The summary paragraph itself: from the phrase that introduces it to the end of that paragraph.</summary>
    private static readonly Regex SummaryParagraph = new(
        @"Pilot engineering complete:.*?(?=\n\s*\n|\z)",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex Done = new(@"Pilot engineering complete:\s*(?<count>\d+)/15 DONE_OUR_SIDE\s*\((?<ids>[^)]*)\)", RegexOptions.Compiled);
    private static readonly Regex Closed = new(@"(?<count>\d+)/15 CLOSED", RegexOptions.Compiled);
    private static readonly Regex Others = new(@"The other\s+(?<count>\d+)\s+rows", RegexOptions.Compiled);
    private static readonly Regex Partial = new(@"(?<count>\d+)\s+PARTIAL\s*\((?<ids>[^)]*)\)", RegexOptions.Compiled);
    private static readonly Regex InProgress = new(@"(?<count>\d+)\s+IN PROGRESS\s*\((?<ids>[^)]*)\)", RegexOptions.Compiled);
    private static readonly Regex NotStarted = new(@"(?<count>\d+)\s+NOT_STARTED\b", RegexOptions.Compiled);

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

        var paragraph = SummaryParagraph.Match(ledger);
        Assert.True(paragraph.Success, "the ledger's summary paragraph could not be found, so this check proved nothing");
        var summary = paragraph.Value;

        // Each table states each milestone once. A second row for one id inside one table is resolved by the rule below -
        // the last row wins - so the count still comes out right while the table says two things about one milestone,
        // which is the defect this file exists for wearing a different coat.
        var tables = Tables(ledger);
        Assert.True(tables.Count >= 2, "the ledger's tables could not be found, so this check proved nothing");
        foreach (var table in tables)
        {
            var repeated = table.GroupBy(id => id, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
            Assert.True(
                repeated.Count == 0,
                "a table states the same milestone more than once: " + string.Join(", ", repeated));
        }

        // And the summary is the last word. A milestone row written below it would be the state the rule above believes,
        // while a reader stops at the summary - the same split the file was fixed for, in the other direction.
        var below = Row.Matches(ledger[paragraph.Index..]).Select(match => match.Groups["id"].Value).ToList();
        Assert.True(
            below.Count == 0,
            "milestone rows below the summary line, where the rule that the last row wins would read them: " + string.Join(", ", below));

        var done = Ids(states, "DONE_OUR_SIDE");
        var partial = Ids(states, "PARTIAL");
        var inProgress = Ids(states, "IN PROGRESS");
        var notStarted = Ids(states, "NOT_STARTED");
        var closed = Ids(states, "CLOSED");

        // Every count and every id list is read from the summary line itself, and compared with the rows.
        States(summary, Done, "DONE_OUR_SIDE", done);
        States(summary, Partial, "PARTIAL", partial);
        States(summary, InProgress, "IN PROGRESS", inProgress);
        States(summary, NotStarted, "NOT_STARTED", notStarted);

        var claimedClosed = Count(summary, Closed, "CLOSED");
        Assert.True(claimedClosed == closed.Count, $"the summary says {claimedClosed} rows are CLOSED; the acceptance rows say {closed.Count}");

        var claimedOthers = Count(summary, Others, "the other rows");
        var others = 15 - done.Count - closed.Count;
        Assert.True(
            claimedOthers == others,
            $"the summary says {claimedOthers} rows are not done; the acceptance rows leave {others}");
    }

    /// <summary>A count and its id list, read out of the summary line and compared with the rows for that state.</summary>
    private static void States(string summary, Regex pattern, string state, IReadOnlyList<string> expected)
    {
        var match = pattern.Match(summary);
        Assert.True(match.Success, $"the summary line does not state the {state} count where it belongs");

        var claimed = int.Parse(match.Groups["count"].Value, System.Globalization.CultureInfo.InvariantCulture);
        Assert.True(
            claimed == expected.Count,
            $"the summary says {claimed} rows are {state}; the acceptance rows say {expected.Count}");

        if (!match.Groups["ids"].Success)
        {
            return;
        }

        var named = match.Groups["ids"].Value
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            named.SequenceEqual(expected),
            $"the summary names a different set of {state} rows than the acceptance rows: "
                + string.Join(", ", named) + " against " + string.Join(", ", expected));
    }

    /// <summary>Each table in the ledger, as the milestone ids it states.</summary>
    private static List<List<string>> Tables(string ledger)
    {
        var tables = new List<List<string>>();

        foreach (Match table in Regex.Matches(ledger, @"(?m)(?:^\|[^\n]*\n?)+"))
        {
            var ids = Row.Matches(table.Value).Select(match => match.Groups["id"].Value).ToList();
            if (ids.Count > 0)
            {
                tables.Add(ids);
            }
        }

        return tables;
    }

    private static int Count(string summary, Regex pattern, string what)
    {
        var match = pattern.Match(summary);
        Assert.True(match.Success, $"the summary line does not state the {what} count where it belongs");
        return int.Parse(match.Groups["count"].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static List<string> Ids(Dictionary<string, string> states, string state) =>
        [.. states.Where(pair => pair.Value == state).Select(pair => pair.Key).OrderBy(id => id, StringComparer.Ordinal)];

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
