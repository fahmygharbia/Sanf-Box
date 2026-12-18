using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// A milestone's evidence file says what state the milestone is in, and the acceptance ledger says the same thing. Twice in
/// one day they disagreed: a row was moved on a green run while the file it points at still opened with the old state and
/// still called proven work blocked, so a reader who opened the file to check the row was told the opposite of the row. Both
/// were fixed by hand, and fixing them by hand is what allowed the next one. This reads every claim out of the evidence files
/// and compares it with the ledger, so a state that changes in one place and not the other fails the build.
/// </summary>
public sealed class EvidenceStateTests
{
    /// <summary>
    /// The five states the ledger defines, and no sixth. The words are matched whole: "IN PROGRESS" carries a space, so a
    /// pattern of capitals would read it as "IN" and quietly compare nothing.
    /// </summary>
    private const string StateWords = "NOT_STARTED|IN PROGRESS|PARTIAL|DONE_OUR_SIDE|CLOSED";

    /// <summary>
    /// Both shapes an evidence file uses: "State: PARTIAL" or "Status: PARTIAL" in the opening paragraph, and the closing
    /// "- SP-002: PARTIAL" line. Every claim in a file is compared rather than the first one, because a file that says one
    /// thing at the top and another at the bottom is exactly the failure this guards.
    /// </summary>
    private static readonly Regex Claim = new(
        $@"\b(?:State|Status):\s*(?<state>{StateWords})\b|^\s*-\s*SP-\d{{3}}\s*(?:state)?:\s*(?<closing>{StateWords})\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex LedgerRow = new(
        @"^\|\s*(?<id>SP-\d{3})\s*\|\s*(?<state>[A-Z_ ]+?)\s*\|",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Multiline);

    [Fact]
    public void EveryEvidenceFileAgreesWithItsLedgerRowAboutItsOwnState()
    {
        var root = RepositoryRoot();
        var ledger = File.ReadAllText(Path.Combine(root, "docs", "commercial", "PILOT-EXECUTION.md"));

        // The file carries two tables. The first one is kept for the SHAs it records and says of itself that it is not the
        // current state, so the later row for an id is the one that counts: reading in document order and overwriting gets
        // that without depending on where either table sits.
        var states = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match row in LedgerRow.Matches(ledger))
        {
            states[row.Groups["id"].Value] = row.Groups["state"].Value;
        }

        Assert.True(states.Count > 0, "no ledger rows were found, so this check proved nothing");

        var evidence = Path.Combine(root, "docs", "commercial", "evidence");
        var wrong = new List<string>();
        var claims = 0;
        var claimed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var document in Directory.EnumerateFiles(evidence, "SP-*.md").OrderBy(file => file, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(document);
            var id = Regex.Match(name, @"^SP-\d{3}").Value;
            if (id.Length == 0 || !states.TryGetValue(id, out var state))
            {
                continue;
            }

            var text = File.ReadAllText(document);

            foreach (Match claim in Claim.Matches(text))
            {
                var stated = claim.Groups["state"].Success ? claim.Groups["state"].Value : claim.Groups["closing"].Value;
                claims++;
                claimed.Add(id);

                if (!string.Equals(stated, state, StringComparison.OrdinalIgnoreCase))
                {
                    var line = text[..claim.Index].Count(character => character == '\n') + 1;
                    wrong.Add($"{name} line {line}: says {stated}, the ledger row for {id} says {state}");
                }
            }
        }

        Assert.True(claims > 0, "no state claims were found in the evidence files, so this check proved nothing");

        // A claim is what the check compares, so a row whose evidence makes none is a row the check cannot see. That is the weaker
        // half of the same defect: SP-011, SP-012, SP-014 and SP-015 carried no state sentence at all and were unguarded while the
        // guard reported success. Every row with an acceptance state must have at least one file that states it.
        var silent = states
            .Where(pair => pair.Value != "NOT_STARTED")
            .Where(pair => !claimed.Contains(pair.Key))
            .Select(pair => pair.Key)
            .OrderBy(id => id, StringComparer.Ordinal)
            .ToList();

        Assert.True(
            silent.Count == 0,
            "these rows have no evidence file that states their state, so this guard cannot see them:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, silent.Select(id => "  " + id)));
        Assert.True(
            wrong.Count == 0,
            "an evidence file disagrees with the ledger about its own state; change the sentence in the same commit as the row:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, wrong));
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
