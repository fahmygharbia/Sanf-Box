using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// Three surfaces, and every screen belongs to exactly one of them. A route added without a shell is a screen with no
/// navigation; a route claimed by two shells is the mixed bar this migration exists to remove. Both are invisible at
/// runtime - the page simply looks odd - so they fail here instead. The same pass checks that the capture job walks every
/// screen, because a screen nobody captures is a screen nobody has looked at.
/// </summary>
public sealed class ShellCoverageTests
{
    private static readonly Regex RoutePath = new(@"path:\s*'(?<path>[^']*)'", RegexOptions.Compiled);
    private static readonly Regex ShellField = new(@"shell:\s*'(?<shell>public|trader|admin)'", RegexOptions.Compiled);

    [Fact]
    public void EveryRouteBelongsToExactlyOneShell()
    {
        var routes = LeafRoutes();

        Assert.True(routes.Count > 0, "no routes were found, so this check proved nothing");

        var unclaimed = routes.Where(route => route.Shell is null).Select(route => route.Path).ToList();
        Assert.True(
            unclaimed.Count == 0,
            "routes that belong to no shell:" + Environment.NewLine + string.Join(Environment.NewLine, unclaimed.Select(path => "  " + path)));

        var claimedTwice = routes
            .GroupBy(route => route.Path, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();
        Assert.True(
            claimedTwice.Count == 0,
            "routes claimed by more than one shell:" + Environment.NewLine + string.Join(Environment.NewLine, claimedTwice.Select(path => "  " + path)));
    }

    [Fact]
    public void EveryShellHasScreensAndNoOtherShellExists()
    {
        var shells = LeafRoutes().Select(route => route.Shell).Where(shell => shell is not null).Distinct().ToList();

        Assert.Equal(new[] { "admin", "public", "trader" }, shells.OrderBy(shell => shell, StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void EveryScreenIsInTheCaptureList()
    {
        var capture = File.ReadAllText(System.IO.Path.Combine(RepositoryRoot(), "frontend", "e2e", "capture.mjs"));
        var missing = new List<string>();

        foreach (var route in LeafRoutes())
        {
            // The root screen is '' in the router and '/' everywhere a person types it.
            var url = route.Path.Length == 0 ? "/" : "/" + route.Path;
            if (!capture.Contains("path: '" + url + "'", StringComparison.Ordinal))
            {
                missing.Add(url);
            }
        }

        Assert.True(
            missing.Count == 0,
            "screens the capture job never opens:" + Environment.NewLine + string.Join(Environment.NewLine, missing.Select(url => "  " + url)));
    }

    /// <summary>
    /// The screens, with the shell that claims them and the URL a person types. A leaf is a route that loads a component;
    /// a parent is a shell, and its path is the prefix its children are relative to - which is why the full path is built
    /// here rather than compared as written, so /suppliers and /admin/suppliers stay two different screens.
    /// </summary>
    private static List<(string Path, string? Shell)> LeafRoutes()
    {
        var text = File.ReadAllText(System.IO.Path.Combine(RepositoryRoot(), "frontend", "src", "app", "app.routes.ts"));
        var matches = RoutePath.Matches(text);
        var routes = new List<(string, string?)>();
        var parent = string.Empty;

        for (var index = 0; index < matches.Count; index++)
        {
            var start = matches[index].Index + matches[index].Length;
            var end = index + 1 < matches.Count ? matches[index + 1].Index : text.Length;
            var block = text[start..end];
            var path = matches[index].Groups["path"].Value;

            // A shell: it mounts a layout component and everything after it is relative to this path until the next one.
            if (block.Contains("component:", StringComparison.Ordinal))
            {
                parent = path;
                continue;
            }

            if (!block.Contains("loadComponent", StringComparison.Ordinal))
            {
                continue;
            }

            var full = (parent + "/" + path).Trim('/');
            var shell = ShellField.Match(block);
            routes.Add((full, shell.Success ? shell.Groups["shell"].Value : null));
        }

        return routes;
    }

    private static string RepositoryRoot([CallerFilePath] string caller = "")
    {
        var directory = new DirectoryInfo(System.IO.Path.GetDirectoryName(caller)!);
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory.FullName, "SanfBox.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}
