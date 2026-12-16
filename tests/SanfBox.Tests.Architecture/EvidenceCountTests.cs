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

    [Fact]
    public void EveryQuotedTestCountMatchesTheFileItNames()
    {
        var root = RepositoryRoot();
        var evidence = Path.Combine(root, "docs", "commercial", "evidence");
        var claims = 0;
        var wrong = new List<string>();

        foreach (var document in Directory.EnumerateFiles(evidence, "*.md"))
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

                var file = TestFile(root, name);
                if (file is null)
                {
                    // A claim about a file that does not exist is worth failing on too: it names something nobody can run.
                    wrong.Add($"{Path.GetFileName(document)}: {name} is quoted but no such test file exists");
                    continue;
                }

                claims++;
                var actual = Regex.Matches(File.ReadAllText(file), @"\[Fact\]").Count;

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
    /// The test file with that name, found by walking the test projects rather than by a path written here, so a file that
    /// moves or is renamed is found rather than silently skipped.
    /// </summary>
    private static string? TestFile(string root, string name)
    {
        var tests = Path.Combine(root, "tests");
        return Directory.Exists(tests)
            ? Directory.EnumerateFiles(tests, name + ".cs", SearchOption.AllDirectories).FirstOrDefault()
            : null;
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
