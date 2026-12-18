using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// The scheduled refresh is the one thing in this product that could read sources without a person asking, so the switch that
/// turns it on must be a person's decision and nothing else's. That is a property of the repository, not of a run: a committed
/// configuration file with the switch on, a test that turns it on, or a settings field that reaches it would each make it
/// possible for the worker to start without the owner saying so.
///
/// Three checks, and they are the whole rule: the shipped default is off, no committed configuration turns it on, and no test
/// does. The last one is not distrust of the tests - it is that a test which switches on an unattended crawler has changed what
/// the suite means, and the next person would not see it in the diff of a test file.
/// </summary>
public sealed class RefreshWorkerGateTests
{
    [Fact]
    public void TheShippedDefaultIsOff()
    {
        var options = new RefreshOptions();

        Assert.False(options.Enabled, "the refresh worker ships enabled, which is a crawler nobody asked for");
    }

    [Fact]
    public void NoCommittedConfigurationTurnsItOn()
    {
        var root = RepositoryRoot();
        var wrong = new List<string>();

        foreach (var file in Directory.EnumerateFiles(root, "appsettings*.json", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}node_modules{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            var text = File.ReadAllText(file);

            // The switch under its own section, in the two spellings a configuration file can use.
            foreach (Match match in Regex.Matches(text, @"""Refresh""\s*:\s*\{(?<body>[^}]*)\}", RegexOptions.Singleline))
            {
                if (Regex.IsMatch(match.Groups["body"].Value, @"""Enabled""\s*:\s*true", RegexOptions.IgnoreCase))
                {
                    wrong.Add($"{Path.GetRelativePath(root, file)}: Refresh:Enabled is true");
                }
            }
        }

        Assert.True(
            wrong.Count == 0,
            "a committed configuration turns the scheduled refresh on; that switch belongs to the owner, not to a file in the repository:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, wrong));
    }

    [Fact]
    public void NoTestTurnsItOn()
    {
        var root = RepositoryRoot();
        var tests = Path.Combine(root, "tests");
        var wrong = new List<string>();

        foreach (var file in Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            if (Regex.IsMatch(text, @"""Refresh:Enabled""\s*,\s*""?true", RegexOptions.IgnoreCase)
                || Regex.IsMatch(text, @"Refresh:Enabled\s*=\s*true", RegexOptions.IgnoreCase))
            {
                wrong.Add(Path.GetRelativePath(root, file));
            }
        }

        Assert.True(
            wrong.Count == 0,
            "a test turns the scheduled refresh on; the suite must not start an unattended crawler:"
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
