using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// The evidence files are the only record of what a milestone actually holds, and they quote how many cases each test file
/// has. Those numbers were wrong three times in two days, always the same way: a test was added and the sentence was
/// updated from memory. This test reads every claim out of the evidence files and counts the facts in the file it names, so
/// a stale number fails the build instead of costing a round trip.
/// </summary>
public sealed class EvidenceCountTests
{
    private static readonly Dictionary<string, int> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1,
        ["two"] = 2,
        ["three"] = 3,
        ["four"] = 4,
        ["five"] = 5,
        ["six"] = 6,
        ["seven"] = 7,
        ["eight"] = 8,
        ["nine"] = 9,
        ["ten"] = 10,
        ["eleven"] = 11,
        ["twelve"] = 12,
    };

    /// <summary>"`SomeTests`, seven cases" and "`SomeTests`, five tests" are the two shapes the files use.</summary>
    private static readonly Regex Claim = new(
        @"`(?<file>\w+Tests)`[^`]{0,60}?(?:,|:)\s*(?<count>[A-Za-z]+|\d+)\s+(?:cases|tests)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Project-wide totals ("unit 458, sources 135") cannot be checked from here without running the other suites, and two of
    /// them went stale in the ledger while the row claimed to be current. So the ledger quotes no totals: the per-file
    /// numbers live in the evidence files, which this test does check, and the ledger points at them.
    /// </summary>
    [Fact]
    public void TheLedgerQuotesNoTestTotalsItCannotCheck()
    {
        var ledger = Path.Combine(RepositoryRoot(), "docs", "commercial", "PILOT-EXECUTION.md");
        // Every shape a total takes: "234 tests", "310 unit tests", "21 database tests", and the "Tests: unit 458" lead-in.
        // The first version of this guard only caught the last shape, which is how four totals in three rows survived it.
        var totals = new Regex(
            @"\b\d+\s+(?:unit\s+|database\s+|sources\s+|documents\s+|architecture\s+)?tests?\b|Tests:[^|\n]*\d+",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        var found = totals.Matches(File.ReadAllText(ledger))
            .Select(match => match.Value.Trim())
            .ToList();

        Assert.True(
            found.Count == 0,
            "the ledger quotes test totals nothing checks; put the number in the evidence file, which EvidenceCountTests reads: "
                + string.Join(" | ", found));
    }

    [Fact]
    public void EveryQuotedTestCountMatchesTheFileItNames()
    {
        var root = RepositoryRoot();
        var claims = 0;
        var wrong = new List<string>();

        // The ledger and the evidence files both quote counts, and a count in the ledger was wrong by one for days because
        // this loop read only the evidence folder. One rule, one place it is applied: every document a claim can live in.
        foreach (var document in Documents(root))
        {
            foreach (Match match in Claim.Matches(File.ReadAllText(document)))
            {
                var name = match.Groups["file"].Value;
                var quoted = match.Groups["count"].Value;
                var expected = Words.TryGetValue(quoted, out var word)
                    ? word
                    : int.TryParse(quoted, out var number) ? number : -1;

                if (expected < 0)
                {
                    continue;
                }

                var files = TestFiles(root, name);
                if (files.Count == 0)
                {
                    // A claim about a file that does not exist is worth failing on too: it names something nobody can run.
                    wrong.Add($"{Path.GetFileName(document)}: {name} is quoted but no such test file exists");
                    continue;
                }

                // Two files with one name means the claim could be checked against the wrong one and pass, so the name has
                // to identify one file before its count means anything.
                if (files.Count > 1)
                {
                    wrong.Add($"{Path.GetFileName(document)}: {name} is quoted and {files.Count} test files are called that: "
                        + string.Join(", ", files.Select(file => Path.GetRelativePath(root, file))));
                    continue;
                }

                claims++;
                var actual = Regex.Matches(File.ReadAllText(files[0]), @"\[Fact\]").Count;

                if (actual != expected)
                {
                    wrong.Add($"{Path.GetFileName(document)}: {name} says {quoted} ({expected}), the file has {actual}");
                }
            }
        }

        Assert.True(claims > 0, "no test counts were found in the evidence files, so this check proved nothing");
        Assert.True(wrong.Count == 0, "stale test counts in the evidence files:" + Environment.NewLine + string.Join(Environment.NewLine, wrong));
    }

    /// <summary>
    /// The cache key's parts, counted in the code and checked against every sentence that quotes the number. This is the
    /// same class of error as a stale test count: the kind was added to the key and two documents went on saying six,
    /// because the sentence was not read when the code changed.
    /// </summary>
    [Fact]
    public void EveryQuotedCacheKeyPartCountMatchesTheCode()
    {
        var root = RepositoryRoot();
        var code = File.ReadAllText(Path.Combine(root, "src", "SanfBox.Application", "Refresh", "CacheKey.cs"));

        var parts = Regex.Match(code, @"new\[\]\s*\{([^}]*)\}");
        Assert.True(parts.Success, "the cache key's parts could not be found in CacheKey.cs, so this check proved nothing");

        var actual = parts.Groups[1].Value.Split(',').Count(part => part.Trim().Length > 0);
        Assert.True(actual > 0, "the cache key hashes no parts");

        var wrong = new List<string>();
        var checkedSentences = 0;

        // Every "N parts" and "all N match" in these files, not only the lines that happen to name the type: the sentence
        // that spells the parts out sits on the line after the one that mentions the key, and a check that skipped it would
        // be blind to the exact claim it exists to guard.
        foreach (var document in Documents(root))
        {
            var text = File.ReadAllText(document);

            foreach (Match claim in Regex.Matches(
                text,
                @"(?<count>one|two|three|four|five|six|seven|eight|nine|ten)\s+parts\b|all\s+(?<count2>one|two|three|four|five|six|seven|eight|nine|ten)\s+match",
                RegexOptions.IgnoreCase))
            {
                var word = (claim.Groups["count"].Success ? claim.Groups["count"] : claim.Groups["count2"]).Value;
                checkedSentences++;

                if (Words[word] != actual)
                {
                    var start = Math.Max(0, claim.Index - 60);
                    var snippet = text.Substring(start, Math.Min(140, text.Length - start)).Replace('\n', ' ');
                    wrong.Add($"{Path.GetFileName(document)}: says {word} ({Words[word]}), the code hashes {actual}: ...{snippet}...");
                }
            }
        }

        Assert.True(checkedSentences > 0, "no part counts were found in the evidence files, so this check proved nothing");
        Assert.True(wrong.Count == 0, "stale cache key part counts:" + Environment.NewLine + string.Join(Environment.NewLine, wrong));
    }

    /// <summary>The evidence files and the ledger, which are where a milestone's claims live.</summary>
    private static IEnumerable<string> Documents(string root)
    {
        var evidence = Path.Combine(root, "docs", "commercial", "evidence");
        if (Directory.Exists(evidence))
        {
            foreach (var file in Directory.EnumerateFiles(evidence, "*.md"))
            {
                yield return file;
            }
        }

        var ledger = Path.Combine(root, "docs", "commercial", "PILOT-EXECUTION.md");
        if (File.Exists(ledger))
        {
            yield return ledger;
        }
    }

    /// <summary>
    /// The test files with that name, found by walking the test projects rather than by a path written here, so a file that
    /// moves or is renamed is found rather than silently skipped.
    /// </summary>
    private static List<string> TestFiles(string root, string name)
    {
        var tests = Path.Combine(root, "tests");
        return Directory.Exists(tests)
            ? Directory.EnumerateFiles(tests, name + ".cs", SearchOption.AllDirectories).ToList()
            : new List<string>();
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
