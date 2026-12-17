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
    /// The defect this check exists for: `/` rendered a shell with an empty outlet, and every test passed. The router takes
    /// the first parent whose path matches the empty URL and activates it even when none of its children match, so two
    /// empty-path shells are an ambiguity the compiler cannot see - and a shell that claims the empty path without a screen
    /// for it is a header drawn around nothing.
    /// </summary>
    [Fact]
    public void TheEmptyPathBelongsToOneShellAndThatShellHasAScreenForIt()
    {
        var parents = ShellParents();

        Assert.True(parents.Count > 0, "no shell parents were found, so this check proved nothing");

        var empty = parents.Where(parent => parent.Path.Length == 0).ToList();
        Assert.True(empty.Count > 0, "no shell owns the empty path, so the index route has no shell");

        // The router takes the first parent whose path matches the empty URL and activates it even when none of its children
        // match, so the first empty-path shell is the one that owns `/` and it must have a screen there. A second one is fine
        // only if it has no screen for the empty path, because that screen could never be reached.
        Assert.True(
            empty[0].Children.Contains(string.Empty),
            "the first shell claiming the empty path has no screen for it, so / renders " + empty[0].Shell + " around an empty outlet");

        var unreachable = empty.Skip(1).Where(parent => parent.Children.Contains(string.Empty)).Select(parent => parent.Shell).ToList();
        Assert.True(
            unreachable.Count == 0,
            "a later shell also claims a screen for the empty path, which can never render: " + string.Join(", ", unreachable));

        var shared = parents
            .Where(parent => parent.Path.Length > 0)
            .GroupBy(parent => parent.Path, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();
        Assert.True(
            shared.Count == 0,
            "paths claimed by more than one shell: " + string.Join(", ", shared.Select(path => "'" + path + "'")));
    }

    /// <summary>The shell parents: their path, the shell that mounts them, and the child paths they declare.</summary>
    private static List<(string Path, string Shell, List<string> Children)> ShellParents()
    {
        var text = File.ReadAllText(System.IO.Path.Combine(RepositoryRoot(), "frontend", "src", "app", "app.routes.ts"));
        var matches = RoutePath.Matches(text);
        var parents = new List<(string, string, List<string>)>();

        for (var index = 0; index < matches.Count; index++)
        {
            var start = matches[index].Index + matches[index].Length;
            var end = index + 1 < matches.Count ? matches[index + 1].Index : text.Length;
            var block = text[start..end];

            if (!block.Contains("component:", StringComparison.Ordinal))
            {
                continue;
            }

            var shell = ShellField.Match(block);
            var children = new List<string>();

            // Everything up to the next parent belongs to this one.
            for (var child = index + 1; child < matches.Count; child++)
            {
                var childEnd = child + 1 < matches.Count ? matches[child + 1].Index : text.Length;
                var childBlock = text[(matches[child].Index + matches[child].Length)..childEnd];
                if (childBlock.Contains("component:", StringComparison.Ordinal))
                {
                    break;
                }

                if (childBlock.Contains("loadComponent", StringComparison.Ordinal))
                {
                    children.Add(matches[child].Groups["path"].Value);
                }
            }

            parents.Add((matches[index].Groups["path"].Value, shell.Success ? shell.Groups["shell"].Value : "unknown", children));
        }

        return parents;
    }

    /// <summary>
    /// The reason the shells exist: a trader's navigation must not carry an admin's screens, and neither may offer a
    /// destination that is not a screen. A link added to the wrong list is how the mixed bar comes back, one item at a time.
    /// </summary>
    [Fact]
    public void NoShellOffersAnotherShellsScreen()
    {
        var links = File.ReadAllText(System.IO.Path.Combine(RepositoryRoot(), "frontend", "src", "app", "shells", "shell-links.ts"));
        var trader = Section(links, "export function traderGroups", "export function adminGroups");
        var admin = Section(links, "export function adminGroups", "export function activePath");
        var screens = LeafRoutes().Select(route => "/" + route.Path).ToHashSet(StringComparer.Ordinal);

        var traderPaths = LinkPaths(trader);
        var adminPaths = LinkPaths(admin);

        Assert.True(traderPaths.Count > 0 && adminPaths.Count > 0, "no links were found, so this check proved nothing");

        Assert.True(
            traderPaths.All(path => !path.StartsWith("/admin", StringComparison.Ordinal)),
            "a trader's navigation offers an admin screen: " + string.Join(", ", traderPaths.Where(path => path.StartsWith("/admin", StringComparison.Ordinal))));

        Assert.True(
            adminPaths.All(path => path.StartsWith("/admin", StringComparison.Ordinal)),
            "the admin console offers a screen outside it: " + string.Join(", ", adminPaths.Where(path => !path.StartsWith("/admin", StringComparison.Ordinal))));

        var nowhere = traderPaths.Concat(adminPaths).Where(path => !screens.Contains(path)).ToList();
        Assert.True(
            nowhere.Count == 0,
            "navigation that leads to no screen:" + Environment.NewLine + string.Join(Environment.NewLine, nowhere.Select(path => "  " + path)));
    }

    private static List<string> LinkPaths(string section) =>
        Regex.Matches(section, @"path:\s*'(?<path>[^']*)'")
            .Select(match => match.Groups["path"].Value)
            .ToList();

    private static string Section(string text, string from, string to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal);
        var end = text.IndexOf(to, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "the navigation lists are not where this check expects them");
        return text[start..end];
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
