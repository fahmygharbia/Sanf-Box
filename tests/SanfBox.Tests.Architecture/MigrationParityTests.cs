using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// The two engines keep their own migrations, so a table added for one engine and not the other compiles, passes every unit
/// test, and fails on the deployment that uses the other engine. This checks the pair from the files themselves: every
/// migration in one engine has one with the same name at the same point in the other engine's history, each has the designer
/// file EF needs, each carries the id its file name says it does, and each is written against its own engine's context.
///
/// The folders are found rather than named. An earlier version of this check read one hardcoded folder per engine, and the
/// repository had grown a second folder holding a third of the migrations - so a migration added for one engine only, in the
/// half the check did not open, would have passed the build. A check that cannot see a migration does not guard it.
/// </summary>
public sealed class MigrationParityTests
{
    private static readonly Regex Migration = new(@"^(?<stamp>\d+)_(?<name>\w+)\.cs$", RegexOptions.Compiled);
    private static readonly Regex DeclaresMigration = new(@"class\s+\w+\s*:\s*Migration\b", RegexOptions.Compiled);
    private static readonly Regex IdAttribute = new(@"\[Migration\(""(?<id>[^""]+)""\)\]", RegexOptions.Compiled);
    private static readonly Regex ContextAttribute = new(@"\[DbContext\(typeof\((?<context>\w+)\)\)\]", RegexOptions.Compiled);

    /// <summary>One migration file: the engine it belongs to, its stamp, its name, and the folder it lives in.</summary>
    private sealed record MigrationFile(string Engine, string Folder, string Stamp, string Name)
    {
        public string FileName => Stamp + "_" + Name + ".cs";

        public string DesignerName => Stamp + "_" + Name + ".Designer.cs";

        public long Order => long.Parse(Stamp, System.Globalization.CultureInfo.InvariantCulture);
    }

    [Fact]
    public void EveryMigrationExistsForBothEngines()
    {
        var root = RepositoryRoot();
        var engines = EngineFolders(root);

        Assert.Equal(new[] { "Postgres", "SqlServer" }, engines.Keys.ToArray());

        foreach (var engine in engines.Keys)
        {
            var migrations = Migrations(root, engine);
            Assert.True(migrations.Count > 0, "no " + engine + " migrations were found, so this check proved nothing");

            var duplicated = migrations
                .GroupBy(migration => migration.Name, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToList();
            Assert.True(
                duplicated.Count == 0,
                "the same migration name appears twice for " + engine + ", which is two migrations with one id: " + string.Join(", ", duplicated));
        }

        var sqlServer = Migrations(root, "SqlServer");
        var postgres = Migrations(root, "Postgres");

        var missing = sqlServer.Where(migration => postgres.All(other => other.Name != migration.Name)).Select(migration => migration.Name).ToList();
        var extra = postgres.Where(migration => sqlServer.All(other => other.Name != migration.Name)).Select(migration => migration.Name).ToList();

        Assert.True(
            missing.Count == 0 && extra.Count == 0,
            "migrations that exist for one engine only:"
                + Environment.NewLine
                + string.Join(Environment.NewLine, missing.Select(name => "  SQL Server only: " + name).Concat(extra.Select(name => "  Postgres only: " + name))));

        // The same name is only the same migration if it is applied at the same point: a change that depends on an earlier one
        // runs before it on one engine and after it on the other, and only one of those orders can be right.
        var sqlServerOrder = sqlServer.OrderBy(migration => migration.Order).Select(migration => migration.Name).ToList();
        var postgresOrder = postgres.OrderBy(migration => migration.Order).Select(migration => migration.Name).ToList();

        var first = Enumerable.Range(0, Math.Min(sqlServerOrder.Count, postgresOrder.Count))
            .FirstOrDefault(index => sqlServerOrder[index] != postgresOrder[index], -1);

        Assert.True(
            first < 0,
            "the two engines apply the same migrations in a different order:"
                + Environment.NewLine
                + "  SQL Server: " + string.Join(", ", sqlServerOrder.Skip(Math.Max(0, first - 1)).Take(3))
                + Environment.NewLine
                + "  Postgres:   " + string.Join(", ", postgresOrder.Skip(Math.Max(0, first - 1)).Take(3)));
    }

    [Fact]
    public void EveryMigrationHasItsDesignerFile()
    {
        var root = RepositoryRoot();
        var incomplete = new List<string>();

        foreach (var migration in AllMigrations(root))
        {
            var designer = Path.Combine(migration.Folder, migration.DesignerName);
            if (!File.Exists(designer))
            {
                incomplete.Add(migration.Engine + "/" + migration.FileName);
            }
        }

        Assert.True(
            incomplete.Count == 0,
            "migrations without their designer file:" + Environment.NewLine + string.Join(Environment.NewLine, incomplete));
    }

    /// <summary>
    /// EF records the id inside the file, not the file name, in `__EFMigrationsHistory`. A migration renamed on disk keeps
    /// its old id, so the folder says one thing and the database records another - and the next migration's ordering is read
    /// from the id that nobody wrote down.
    /// </summary>
    [Fact]
    public void EveryMigrationIdMatchesItsFileName()
    {
        var root = RepositoryRoot();
        var wrong = new List<string>();

        foreach (var migration in AllMigrations(root))
        {
            var designer = Path.Combine(migration.Folder, migration.DesignerName);
            if (!File.Exists(designer))
            {
                continue;
            }

            var id = IdAttribute.Match(File.ReadAllText(designer));
            if (!id.Success)
            {
                wrong.Add(migration.Engine + "/" + migration.DesignerName + " declares no migration id");
                continue;
            }

            if (id.Groups["id"].Value != migration.Stamp + "_" + migration.Name)
            {
                wrong.Add(migration.Engine + "/" + migration.DesignerName + " carries the id " + id.Groups["id"].Value);
            }
        }

        Assert.True(
            wrong.Count == 0,
            "migrations whose id is not their file name:" + Environment.NewLine + string.Join(Environment.NewLine, wrong));
    }

    /// <summary>
    /// A migration is applied by the context it names, so a Postgres migration carrying the SQL Server context is a change
    /// that engine never gets - and every test that runs migrations on SQL Server still passes.
    /// </summary>
    [Fact]
    public void EveryMigrationTargetsItsEnginesContext()
    {
        var root = RepositoryRoot();
        var wrong = new List<string>();

        foreach (var migration in AllMigrations(root))
        {
            var designer = Path.Combine(migration.Folder, migration.DesignerName);
            if (!File.Exists(designer))
            {
                continue;
            }

            var context = ContextAttribute.Match(File.ReadAllText(designer));
            if (!context.Success)
            {
                wrong.Add(migration.Engine + "/" + migration.DesignerName + " names no context");
                continue;
            }

            if (!context.Groups["context"].Value.Contains(migration.Engine, StringComparison.OrdinalIgnoreCase))
            {
                wrong.Add(migration.Engine + "/" + migration.DesignerName + " is written against " + context.Groups["context"].Value);
            }
        }

        Assert.True(
            wrong.Count == 0,
            "migrations written against another engine's context:" + Environment.NewLine + string.Join(Environment.NewLine, wrong));
    }

    /// <summary>
    /// The other half of finding the folders: a migration in a folder this suite does not open is a migration nothing here
    /// checks, so every file that declares itself a migration has to be inside one of them.
    /// </summary>
    [Fact]
    public void EveryMigrationIsInAFolderThisSuiteReads()
    {
        var root = RepositoryRoot();
        var folders = EngineFolders(root).Values.SelectMany(found => found).ToHashSet(StringComparer.Ordinal);
        Assert.True(folders.Count > 0, "no migration folders were found, so this check proved nothing");

        var strays = new List<string>();
        var seen = 0;

        foreach (var file in SourceFiles(Path.Combine(root, "src"), "*.cs"))
        {
            if (!DeclaresMigration.IsMatch(File.ReadAllText(file)))
            {
                continue;
            }

            seen++;
            if (!folders.Contains(Path.GetDirectoryName(file)!))
            {
                strays.Add(Path.GetRelativePath(root, file));
            }
        }

        Assert.True(seen > 0, "no file declares itself a migration, so this check proved nothing");
        Assert.True(
            strays.Count == 0,
            "migrations in a folder nothing here reads:" + Environment.NewLine + string.Join(Environment.NewLine, strays));
    }

    /// <summary>Every engine's folders, found by shape: a directory named for an engine whose parent is named Migrations.</summary>
    private static SortedDictionary<string, List<string>> EngineFolders(string root)
    {
        var folders = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var directory in Directories(Path.Combine(root, "src")))
        {
            if (!string.Equals(Path.GetFileName(Path.GetDirectoryName(directory)), "Migrations", StringComparison.Ordinal))
            {
                continue;
            }

            var engine = Path.GetFileName(directory);
            if (!folders.TryGetValue(engine, out var list))
            {
                folders[engine] = list = new List<string>();
            }

            list.Add(directory);
        }

        return folders;
    }

    /// <summary>Every migration file for one engine, across every folder that engine's migrations live in.</summary>
    private static List<MigrationFile> Migrations(string root, string engine) =>
        EngineFolders(root).TryGetValue(engine, out var folders)
            ? folders.SelectMany(folder => In(folder, engine)).ToList()
            : new List<MigrationFile>();

    private static List<MigrationFile> AllMigrations(string root) =>
        EngineFolders(root).SelectMany(engine => engine.Value.SelectMany(folder => In(folder, engine.Key))).ToList();

    private static IEnumerable<MigrationFile> In(string folder, string engine)
    {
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
                yield return new MigrationFile(engine, folder, match.Groups["stamp"].Value, match.Groups["name"].Value);
            }
        }
    }

    /// <summary>Directories under a path, without walking build output or the repository's own history.</summary>
    private static IEnumerable<string> Directories(string path)
    {
        foreach (var directory in Directory.EnumerateDirectories(path))
        {
            var name = Path.GetFileName(directory);
            if (name is "bin" or "obj" or "node_modules" or ".git")
            {
                continue;
            }

            yield return directory;

            foreach (var nested in Directories(directory))
            {
                yield return nested;
            }
        }
    }

    /// <summary>Files of a pattern under a path, walked the same way.</summary>
    private static IEnumerable<string> SourceFiles(string path, string pattern)
    {
        foreach (var file in Directory.EnumerateFiles(path, pattern))
        {
            yield return file;
        }

        foreach (var directory in Directories(path))
        {
            foreach (var file in Directory.EnumerateFiles(directory, pattern))
            {
                yield return file;
            }
        }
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
