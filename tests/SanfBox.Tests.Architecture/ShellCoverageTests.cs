using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// Three surfaces, and every screen belongs to exactly one of them. A route added without a shell is a screen with no
/// navigation; a route claimed by two shells is the mixed bar this migration exists to remove. Both are invisible at
/// runtime - the page simply looks odd - so they fail here instead. The same pass checks that the capture job walks every
/// screen, because a screen nobody captures is a screen nobody has looked at, and that it opens nothing else, because a
/// capture of a path the router no longer has lands on the wildcard redirect and photographs the wrong screen while
/// passing every check that the job makes about the picture.
///
/// What a route *is* comes from its shape in the file, not from the label on it: a route with children mounts a shell, a
/// route that names a component is a screen, a route that only redirects is neither. The label each screen carries is then
/// held against the shell it is actually nested under, so a screen copied from another shell's block and left with that
/// shell's label fails here rather than passing as a screen that belongs to one surface and sits in another.
/// </summary>
public sealed class ShellCoverageTests
{
    private static readonly Regex RoutePath = new(@"path:\s*'(?<path>[^']*)'", RegexOptions.Compiled);
    private static readonly Regex ShellField = new(@"shell:\s*'(?<shell>public|trader|admin)'", RegexOptions.Compiled);
    private static readonly Regex ComponentField = new(@"(?<!load)component:\s*(?<name>[A-Za-z0-9_]+)", RegexOptions.Compiled);

    private enum Shape
    {
        /// <summary>Declares children, so it mounts a shell.</summary>
        Shell,

        /// <summary>Names a component, so it is a screen.</summary>
        Screen,

        /// <summary>Only redirects.</summary>
        Redirect,

        /// <summary>A route this check cannot classify, which is a route nothing below can guard.</summary>
        Unrecognised,
    }

    /// <summary>One route as the router file declares it, with the shell it is nested under rather than the one it claims.</summary>
    private sealed record Declared(
        int Index,
        string Path,
        Shape Shape,
        string? DeclaredShell,
        int? ParentIndex,
        string? ParentShell,
        string? Component)
    {
        /// <summary>The URL a person types. A screen's path is already the full one.</summary>
        public string Url => Path.Length == 0 ? "/" : "/" + Path;
    }

    [Fact]
    public void EveryRouteIsAShellAScreenOrARedirect()
    {
        var declarations = Declarations();

        Assert.True(declarations.Count > 0, "no routes were found, so this check proved nothing");

        // A route shape this file does not know is a route no check below can see: it would be counted as nothing at all,
        // and a screen written that way would never have to belong to a shell or appear in the capture list.
        var unknown = declarations
            .Where(declaration => declaration.Shape == Shape.Unrecognised)
            .Select(declaration => "'" + declaration.Path + "'")
            .ToList();
        Assert.True(
            unknown.Count == 0,
            "routes that are neither a shell, a screen nor a redirect:" + Environment.NewLine + string.Join(Environment.NewLine, unknown.Select(path => "  " + path)));

        Assert.True(
            declarations.Any(declaration => declaration.Shape == Shape.Shell),
            "no shell routes were found, so the shape check proved nothing");
        Assert.True(
            declarations.Any(declaration => declaration.Shape == Shape.Screen),
            "no screen routes were found, so the shape check proved nothing");
    }

    [Fact]
    public void EveryRouteBelongsToExactlyOneShell()
    {
        var screens = Screens();

        Assert.True(screens.Count > 0, "no routes were found, so this check proved nothing");

        var unclaimed = screens.Where(route => route.DeclaredShell is null).Select(route => route.Url).ToList();
        Assert.True(
            unclaimed.Count == 0,
            "routes that belong to no shell:" + Environment.NewLine + string.Join(Environment.NewLine, unclaimed.Select(path => "  " + path)));

        // A screen whose label is a shell but which is nested under no shell has no bar at all, whatever it says about itself.
        var outside = screens.Where(route => route.ParentShell is null).Select(route => route.Url).ToList();
        Assert.True(
            outside.Count == 0,
            "routes nested under no shell:" + Environment.NewLine + string.Join(Environment.NewLine, outside.Select(path => "  " + path)));

        var mislabelled = screens
            .Where(route => route.DeclaredShell is not null && route.ParentShell is not null && route.DeclaredShell != route.ParentShell)
            .Select(route => route.Url + " declares the " + route.DeclaredShell + " shell but is nested under the " + route.ParentShell + " shell")
            .ToList();
        Assert.True(
            mislabelled.Count == 0,
            "screens labelled with a shell they are not in:" + Environment.NewLine + string.Join(Environment.NewLine, mislabelled.Select(line => "  " + line)));

        var claimedTwice = screens
            .GroupBy(route => route.Url, StringComparer.Ordinal)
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
        var declarations = Declarations();
        var shells = declarations.Where(declaration => declaration.Shape == Shape.Shell).ToList();

        Assert.True(shells.Count > 0, "no shell routes were found, so this check proved nothing");

        Assert.Equal(
            new[] { "admin", "public", "trader" },
            shells.Select(shell => shell.DeclaredShell ?? "unknown").Distinct().OrderBy(shell => shell, StringComparer.Ordinal).ToArray());

        // A shell mounted around no screen is a bar a person can reach and nothing else.
        var empty = shells
            .Where(shell => !declarations.Any(declaration => declaration.Shape == Shape.Screen && declaration.ParentIndex == shell.Index))
            .Select(shell => "'" + shell.DeclaredShell + "' at '" + shell.Url + "'")
            .ToList();
        Assert.True(
            empty.Count == 0,
            "shells with no screens in them: " + string.Join(", ", empty));
    }

    [Fact]
    public void EveryScreenIsInTheCaptureList()
    {
        var captured = CapturePaths();
        Assert.True(captured.Count > 0, "the capture list was read as empty, so this check proved nothing");

        var missing = Screens()
            .Where(route => !captured.Contains(route.Url, StringComparer.Ordinal))
            .Select(route => route.Url)
            .ToList();

        Assert.True(
            missing.Count == 0,
            "screens the capture job never opens:" + Environment.NewLine + string.Join(Environment.NewLine, missing.Select(url => "  " + url)));
    }

    /// <summary>
    /// The other direction. A capture of a path the router no longer has follows the wildcard redirect to `/` and shoots
    /// the wrong screen: the job passes its own checks - an outlet with text in it, images that loaded, no overflow - and
    /// the artifact claims a picture of a screen that was never opened.
    /// </summary>
    [Fact]
    public void EveryCaptureIsAScreen()
    {
        var screens = Screens().Select(route => route.Url).ToHashSet(StringComparer.Ordinal);
        Assert.True(screens.Count > 0, "no screens were found, so this check proved nothing");

        var stray = CapturePaths()
            .Where(path => !screens.Contains(path))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            stray.Count == 0,
            "captures of paths the router has no screen for:" + Environment.NewLine + string.Join(Environment.NewLine, stray.Select(path => "  " + path)));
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
        var declarations = Declarations();
        var shells = declarations.Where(declaration => declaration.Shape == Shape.Shell).ToList();

        Assert.True(shells.Count > 0, "no shell parents were found, so this check proved nothing");

        var empty = shells.Where(shell => shell.Path.Length == 0).ToList();

        // The trader's workspace moved under /app, so the empty URL is answered by a redirect before any shell is chosen. That
        // is the same guarantee this check exists for - / never renders a header around nothing - reached the other way, so the
        // rule is stated for it rather than skipped: the redirect must be a full match, and the path it goes to must be a shell
        // that has a screen for its own empty path.
        var routesFile = File.ReadAllLines(System.IO.Path.Combine(RepositoryRoot(), "frontend", "src", "app", "app.routes.ts"));
        var indexRedirect = routesFile.FirstOrDefault(line => line.Contains("path: ''") && line.Contains("redirectTo"));
        if (indexRedirect is not null)
        {
            Assert.Contains("pathMatch: 'full'", indexRedirect, StringComparison.Ordinal);

            var target = Regex.Match(indexRedirect, @"redirectTo:\s*'(?<to>[^']*)'").Groups["to"].Value;
            Assert.False(string.IsNullOrWhiteSpace(target), "the index redirect names no path");

            var targetShell = shells.FirstOrDefault(shell => string.Equals(shell.Path, target, StringComparison.Ordinal));
            Assert.True(targetShell is not null, "the index redirect goes to '" + target + "', which is not a shell");

            // A screen's path is the full one, so the shell's own landing screen is the one whose URL is the shell's path.
            Assert.True(
                declarations.Any(declaration => declaration.Shape == Shape.Screen && declaration.Url == "/" + target),
                "the index redirect goes to '" + target + "', and no screen answers that path");

            return;
        }

        Assert.True(empty.Count > 0, "no shell owns the empty path, so the index route has no shell");

        bool HasEmptyScreen(Declared shell) =>
            declarations.Any(declaration => declaration.Shape == Shape.Screen && declaration.ParentIndex == shell.Index && declaration.Path.Length == 0);

        // The router takes the first parent whose path matches the empty URL and activates it even when none of its children
        // match, so the first empty-path shell is the one that owns `/` and it must have a screen there. A second one is fine
        // only if it has no screen for the empty path, because that screen could never be reached.
        Assert.True(
            HasEmptyScreen(empty[0]),
            "the first shell claiming the empty path has no screen for it, so / renders " + empty[0].DeclaredShell + " around an empty outlet");

        var unreachable = empty.Skip(1).Where(HasEmptyScreen).Select(shell => shell.DeclaredShell).ToList();
        Assert.True(
            unreachable.Count == 0,
            "a later shell also claims a screen for the empty path, which can never render: " + string.Join(", ", unreachable));

        var shared = shells
            .Where(shell => shell.Path.Length > 0)
            .GroupBy(shell => shell.Path, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();
        Assert.True(
            shared.Count == 0,
            "paths claimed by more than one shell: " + string.Join(", ", shared.Select(path => "'" + path + "'")));
    }

    /// <summary>
    /// The reason the shells exist: a trader's navigation must not carry an admin's screens, and neither may offer a
    /// destination that is not a screen. A link added to the wrong list is how the mixed bar comes back, one item at a time.
    ///
    /// The item's own path is checked as well as its matches, because the path is what the bar navigates to and the matches
    /// are what decides which item is lit: an item whose matches leave out its own path is a destination that never looks
    /// active, and a match pointing at a path that is not a screen lights the item on a page that does not exist.
    /// </summary>
    [Fact]
    public void NoShellOffersAnotherShellsScreen()
    {
        var links = File.ReadAllText(System.IO.Path.Combine(RepositoryRoot(), "frontend", "src", "app", "shells", "shell-links.ts"));
        var trader = Section(links, "export function traderGroups", "export function adminGroups");
        var admin = Section(links, "export function adminGroups", "export function activePath");
        var screens = Screens().Select(route => route.Url).ToHashSet(StringComparer.Ordinal);

        var traderItems = NavItems(trader);
        var adminItems = NavItems(admin);

        Assert.True(traderItems.Count > 0 && adminItems.Count > 0, "no links were found, so this check proved nothing");

        Assert.True(
            traderItems.All(item => !item.Path.StartsWith("/admin", StringComparison.Ordinal)),
            "a trader's navigation offers an admin screen: " + string.Join(", ", traderItems.Where(item => item.Path.StartsWith("/admin", StringComparison.Ordinal)).Select(item => item.Path)));

        Assert.True(
            adminItems.All(item => item.Path.StartsWith("/admin", StringComparison.Ordinal)),
            "the admin console offers a screen outside it: " + string.Join(", ", adminItems.Where(item => !item.Path.StartsWith("/admin", StringComparison.Ordinal)).Select(item => item.Path)));

        var nowhere = traderItems.Concat(adminItems).Where(item => !screens.Contains(item.Path)).Select(item => item.Path).ToList();
        Assert.True(
            nowhere.Count == 0,
            "navigation that leads to no screen:" + Environment.NewLine + string.Join(Environment.NewLine, nowhere.Select(path => "  " + path)));

        var selfless = traderItems.Concat(adminItems).Where(item => !item.Matches.Contains(item.Path, StringComparer.Ordinal)).Select(item => item.Path).ToList();
        Assert.True(
            selfless.Count == 0,
            "navigation items whose own path never lights them:" + Environment.NewLine + string.Join(Environment.NewLine, selfless.Select(path => "  " + path)));

        var strayMatches = traderItems
            .Concat(adminItems)
            .SelectMany(item => item.Matches.Where(match => !screens.Contains(match)).Select(match => item.Path + " matches " + match))
            .ToList();
        Assert.True(
            strayMatches.Count == 0,
            "navigation that lights on a path with no screen:" + Environment.NewLine + string.Join(Environment.NewLine, strayMatches.Select(line => "  " + line)));

        var crossed = traderItems
            .SelectMany(item => item.Matches.Where(match => match.StartsWith("/admin", StringComparison.Ordinal)).Select(match => item.Path + " matches " + match))
            .Concat(adminItems.SelectMany(item => item.Matches.Where(match => !match.StartsWith("/admin", StringComparison.Ordinal)).Select(match => item.Path + " matches " + match)))
            .ToList();
        Assert.True(
            crossed.Count == 0,
            "navigation that lights on another shell's screen:" + Environment.NewLine + string.Join(Environment.NewLine, crossed.Select(line => "  " + line)));
    }

    /// <summary>A navigation item: the path it navigates to, and every path it claims for itself.</summary>
    private sealed record NavItem(string Path, List<string> Matches);

    private static List<NavItem> NavItems(string section)
    {
        var items = new List<NavItem>();

        // One item per line: the path, the label, the glyph and the matches, with no braces inside.
        foreach (Match item in Regex.Matches(section, @"\{[^{}]*path:\s*'(?<path>[^']*)'[^{}]*matches:\s*\[(?<matches>[^\]]*)\][^{}]*\}"))
        {
            var matches = Regex.Matches(item.Groups["matches"].Value, @"'(?<match>[^']*)'")
                .Select(match => match.Groups["match"].Value)
                .ToList();
            items.Add(new NavItem(item.Groups["path"].Value, matches));
        }

        return items;
    }

    private static string Section(string text, string from, string to)
    {
        var start = text.IndexOf(from, StringComparison.Ordinal);
        var end = text.IndexOf(to, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "the navigation lists are not where this check expects them");
        return text[start..end];
    }

    private static List<Declared> Screens() => Declarations().Where(declaration => declaration.Shape == Shape.Screen).ToList();

    /// <summary>
    /// Every route in the router file, in order, each with the shell it is nested under. A route's block is the text from
    /// its own path to the next one, which is why a screen's `shell:` is read from the block that begins at its path and its
    /// parent is the last shell before it: the two are separate facts, and a screen that carries the wrong one is exactly
    /// what this file exists to catch.
    /// </summary>
    private static List<Declared> Declarations()
    {
        var text = File.ReadAllText(System.IO.Path.Combine(RepositoryRoot(), "frontend", "src", "app", "app.routes.ts"));
        var matches = RoutePath.Matches(text);
        var declarations = new List<Declared>();
        Declared? parent = null;

        for (var index = 0; index < matches.Count; index++)
        {
            var start = matches[index].Index + matches[index].Length;
            var end = index + 1 < matches.Count ? matches[index + 1].Index : text.Length;
            var block = text[start..end];
            var path = matches[index].Groups["path"].Value;
            var shell = ShellField.Match(block);
            var declaredShell = shell.Success ? shell.Groups["shell"].Value : null;
            var component = ComponentField.Match(block);
            var componentName = component.Success ? component.Groups["name"].Value : block.Contains("loadComponent", StringComparison.Ordinal) ? "loadComponent" : null;

            var shape = block.Contains("children:", StringComparison.Ordinal)
                ? Shape.Shell
                : componentName is not null
                    ? Shape.Screen
                    : block.Contains("redirectTo:", StringComparison.Ordinal)
                        ? Shape.Redirect
                        : Shape.Unrecognised;

            var fullPath = shape == Shape.Screen
                ? ((parent?.Path ?? string.Empty) + "/" + path).Trim('/')
                : path;

            var declaration = new Declared(
                index,
                fullPath,
                shape,
                declaredShell,
                parent?.Index,
                parent?.DeclaredShell,
                componentName);

            declarations.Add(declaration);

            if (shape == Shape.Shell)
            {
                parent = declaration;
            }
        }

        return declarations;
    }

    /// <summary>
    /// The paths the capture job opens, read from its own list, with the query string dropped because a query is a state of
    /// a screen rather than another screen.
    /// </summary>
    private static List<string> CapturePaths()
    {
        var text = File.ReadAllText(System.IO.Path.Combine(RepositoryRoot(), "frontend", "e2e", "capture.mjs"));
        var start = text.IndexOf("const routes = [", StringComparison.Ordinal);
        var end = start < 0 ? -1 : text.IndexOf("\n];", start, StringComparison.Ordinal);
        Assert.True(start >= 0 && end > start, "the capture list is not where this check expects it");

        return RoutePath.Matches(text[start..end])
            .Select(match => match.Groups["path"].Value.Split('?')[0])
            .ToList();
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
