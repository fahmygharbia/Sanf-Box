using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// The two engines keep their own migrations, so a table added for one engine and not the other compiles, passes every unit
/// test, and fails on the deployment that uses the other engine. This checks the pair from the file names: every migration
/// in one engine has one with the same name in the other, and each has the designer file EF needs to keep the model
/// snapshot in step.
/// </summary>
public sealed class MigrationParityTests
{
    private static readonly Regex Migration = new(@"^(?<stamp>\d+)_(?<name>\w+)\.cs$", RegexOptions.Compiled);

    [Fact]
    public void EveryMigrationExistsForBothEngines()
    {
        var root = RepositoryRoot();
        var sqlServer = Migrations(root, "SqlServer");
        var postgres = Migrations(root, "Postgres");

        Assert.True(sqlServer.Count > 0, "no SQL Server migrations were found, so this check proved nothing");

        var missing = sqlServer.Where(name => !postgres.Contains(name)).ToList();
        var extra = postgres.Where(name => !sqlServer.Contains(name)).ToList();

        Assert.True(
            missing.Count == 0 && extra.Count == 0,
            "migrations that exist for one engine only:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, missing.Select(name => "  SQL Server only: " + name).Concat(extra.Select(name => "  Postgres only: " + name))));
    }

    [Fact]
    public void EveryMigrationHasItsDesignerFile()
    {
        var root = RepositoryRoot();
        var incomplete = new List<string>();

        foreach (var engine in new[] { "SqlServer", "Postgres" })
        {
            var folder = Path.Combine(root, "src", "SanfBox.Infrastructure", "Migrations", engine);
            foreach (var file in Directory.EnumerateFiles(folder, "*.cs"))
            {
                var name = Path.GetFileName(file);
                if (!Migration.IsMatch(name) || name.EndsWith(".Designer.cs", StringComparison.Ordinal))
                {
                    continue;
                }

                var designer = Path.Combine(folder, Path.GetFileNameWithoutExtension(name) + ".Designer.cs");
                if (!File.Exists(designer))
                {
                    incomplete.Add(engine + "/" + name);
                }
            }
        }

        Assert.True(
            incomplete.Count == 0,
            "migrations without their designer file:" + Environment.NewLine + string.Join(Environment.NewLine, incomplete));
    }

    /// <summary>The migration names in one engine's folder, without the designer files.</summary>
    private static HashSet<string> Migrations(string root, string engine)
    {
        var folder = Path.Combine(root, "src", "SanfBox.Infrastructure", "Migrations", engine);
        var names = new HashSet<string>(StringComparer.Ordinal);

        if (!Directory.Exists(folder))
        {
            return names;
        }

        foreach (var file in Directory.EnumerateFiles(folder, "*.cs"))
        {
            var name = Path.GetFileName(file);
            if (name.EndsWith(".Designer.cs", StringComparison.Ordinal))
            {
                continue;
            }

            var match = Migration.Match(name);
            if (match.Success)
            {
                names.Add(match.Groups["name"].Value);
            }
        }

        return names;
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
