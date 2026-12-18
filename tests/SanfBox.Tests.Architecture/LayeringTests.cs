using System.Reflection;
using System.Runtime.CompilerServices;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// The layering, written down as tests. Each rule reads the built assemblies and the source tree, so
/// breaking it turns the build red instead of being caught in review. No rule here is a style opinion:
/// every one of them is a dependency the design does not allow.
/// </summary>
public sealed class LayeringTests
{
    private const string Domain = "SanfBox.Domain";
    private const string Application = "SanfBox.Application";
    private const string Infrastructure = "SanfBox.Infrastructure";
    private const string Api = "SanfBox.Api";
    private const string Cli = "SanfBox.Cli";

    private static Assembly Load(string name) => Assembly.Load(name);

    private static IReadOnlyList<string> References(string assembly) =>
        Load(assembly).GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty).ToList();

    [Fact]
    public void DomainDependsOnNothingElseInTheSolution()
    {
        var forbidden = References(Domain).Where(name => name.StartsWith("SanfBox", StringComparison.Ordinal)).ToList();

        Assert.True(forbidden.Count == 0, $"{Domain} must not reference {string.Join(", ", forbidden)}");
    }

    [Fact]
    public void ApplicationDoesNotReferenceApiCliOrInfrastructure()
    {
        var forbidden = References(Application)
            .Where(name => name.StartsWith("SanfBox", StringComparison.Ordinal))
            .Where(name => name != Domain)
            .ToList();

        Assert.True(forbidden.Count == 0, $"{Application} must not reference {string.Join(", ", forbidden)}");
    }

    [Fact]
    public void InfrastructureDependsOnDomainAndApplicationNeverOnHosts()
    {
        var forbidden = References(Infrastructure).Where(name => name is Api or Cli).ToList();

        Assert.True(forbidden.Count == 0, $"{Infrastructure} must not reference {string.Join(", ", forbidden)}");
    }

    [Fact]
    public void EveryLayerIsOneProjectAndNothingElseIsAProject()
    {
        var root = RepositoryRoot();
        var projects = Directory
            .EnumerateFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.Equal(
            [Api, Application, Cli, Domain, Infrastructure],
            projects);
    }

    [Fact]
    public void BothEnginesMigrationsLiveInsideTheOneInfrastructureProject()
    {
        var root = RepositoryRoot();
        var migrations = Path.Combine(root, "src", Infrastructure, "Migrations");

        Assert.True(Directory.Exists(Path.Combine(migrations, "SqlServer")), "the SQL Server migrations folder is missing");
        Assert.True(Directory.Exists(Path.Combine(migrations, "Postgres")), "the Postgres migrations folder is missing");
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(root, "src"), "*Migrations*.csproj", SearchOption.AllDirectories));

        // And it is the only place they live. They were generated into a second tree once, from the wrong working
        // directory, and this check could not see it: both folders were inside the project, so the sentence above was
        // true while a third of the migrations sat somewhere nobody expected. A migration folder anywhere else fails now.
        var elsewhere = Directory
            .EnumerateDirectories(Path.Combine(root, "src"), "*", SearchOption.AllDirectories)
            .Where(directory => string.Equals(Path.GetFileName(Path.GetDirectoryName(directory)), "Migrations", StringComparison.Ordinal))
            .Where(directory => !Path.GetFullPath(directory).StartsWith(Path.GetFullPath(migrations), StringComparison.Ordinal))
            .Select(directory => Path.GetRelativePath(root, directory))
            .ToList();

        Assert.True(
            elsewhere.Count == 0,
            "migration folders outside the Infrastructure project's Migrations folder: " + string.Join(", ", elsewhere));
    }

    [Fact]
    public void TheTwoHostsDoNotReferenceEachOther()
    {
        Assert.DoesNotContain(Cli, References(Api));
        Assert.DoesNotContain(Api, References(Cli));
    }

    [Fact]
    public void NoProductionAssemblyReferencesATestProject()
    {
        var production = new[]
        {
            Domain, Application, Infrastructure, Api, Cli,
        };

        foreach (var assembly in production)
        {
            var tests = References(assembly).Where(name => name.Contains("Tests", StringComparison.Ordinal)).ToList();
            Assert.True(tests.Count == 0, $"{assembly} must not reference {string.Join(", ", tests)}");
        }
    }

    [Fact]
    public void NamespacesMatchTheFoldersTheyLiveIn()
    {
        var root = RepositoryRoot();
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            {
                continue;
            }

            var relative = Path.GetRelativePath(Path.Combine(root, "src"), file);
            var segments = relative.Split(Path.DirectorySeparatorChar).ToList();
            var expected = string.Join('.', segments.Take(segments.Count - 1));
            var declared = DeclaredNamespace(file);

            if (declared.Length == 0)
            {
                // Top-level statements are the global namespace by design, so a host's own Program.cs may declare none.
                // Anywhere else a type without a namespace cannot match the folder it is in.
                if (segments.Count == 2 && segments[1] == "Program.cs")
                {
                    continue;
                }

                offenders.Add($"{relative} declares no namespace, expected {expected}");
                continue;
            }

            if (!declared.Equals(expected, StringComparison.Ordinal))
            {
                offenders.Add($"{relative} declares {declared}, expected {expected}");
            }
        }

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    /// <summary>
    /// The namespace a file declares, in either form: `namespace X;` on one line, or `namespace X { ... }` around a block.
    /// A file that declares none comes back empty rather than null, because a type in the global namespace cannot match the
    /// folder it lives in - and the first version of this check skipped every file it could not parse, which is the check
    /// failing open on exactly the files most likely to be wrong. The EF migration files are all written as blocks, so that
    /// version did not read a single one of them.
    /// </summary>
    private static string DeclaredNamespace(string file)
    {
        foreach (var line in File.ReadLines(file))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith("namespace ", StringComparison.Ordinal))
            {
                continue;
            }

            var rest = trimmed["namespace ".Length..].Trim();
            var end = rest.IndexOfAny([';', '{']);

            // The brace of a block-scoped namespace sits on the line after the name, so a line with neither is the name.
            return end < 0 ? rest : rest[..end].Trim();
        }

        return string.Empty;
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
