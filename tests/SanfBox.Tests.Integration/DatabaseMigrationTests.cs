using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Integration;

/// <summary>
/// One Infrastructure project holds both engines' migrations. These tests prove the split is real:
/// each engine's migrations live in their own namespace, target their own context, and produce that
/// engine's own SQL. They need no server, so they run everywhere; applying them for real is what the
/// connection-string tests below do when a server is configured.
/// </summary>
public sealed class DatabaseMigrationTests
{
    private const string SqlServerNamespace = "SanfBox.Infrastructure.Migrations.SqlServer";
    private const string PostgresNamespace = "SanfBox.Infrastructure.Migrations.Postgres";

    private static IReadOnlyList<Type> Migrations() =>
        [.. typeof(SanfBoxDbContext).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(Migration).IsAssignableFrom(type))];

    [Fact]
    public void EachEngineHasItsOwnMigrationsInItsOwnNamespace()
    {
        var migrations = Migrations();

        Assert.Contains(migrations, type => type.Namespace == SqlServerNamespace);
        Assert.Contains(migrations, type => type.Namespace == PostgresNamespace);
    }

    [Fact]
    public void EachEnginesMigrationsBelongToThatEnginesContext()
    {
        foreach (var migration in Migrations())
        {
            var context = migration.GetCustomAttribute<DbContextAttribute>()?.ContextType;
            var expected = migration.Namespace == PostgresNamespace
                ? typeof(PostgresSanfBoxDbContext)
                : typeof(SqlServerSanfBoxDbContext);

            Assert.Equal(expected, context);
        }
    }

    [Fact]
    public void SqlServerAndPostgresEachGenerateTheirOwnSchema()
    {
        var sqlServer = Script(new SqlServerSanfBoxDbContext(
            new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>()
                .UseSqlServer("Server=localhost;Database=SanfBox;User Id=sa;Password=Your_password123;TrustServerCertificate=True")
                .Options));

        var postgres = Script(new PostgresSanfBoxDbContext(
            new DbContextOptionsBuilder<PostgresSanfBoxDbContext>()
                .UseNpgsql("Host=localhost;Database=sanfbox;Username=postgres;Password=postgres")
                .Options));

        Assert.Contains("CREATE TABLE [Packs]", sqlServer, StringComparison.Ordinal);
        Assert.Contains("CREATE TABLE \"Packs\"", postgres, StringComparison.Ordinal);
        Assert.NotEqual(sqlServer, postgres);
    }

    [Fact]
    public void TheMigrationListOfEachContextHoldsOnlyItsOwnEngine()
    {
        var sqlServer = AssemblyOf(new SqlServerSanfBoxDbContext(
            new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>()
                .UseSqlServer("Server=localhost;Database=SanfBox;User Id=sa;Password=Your_password123;TrustServerCertificate=True")
                .Options));
        var postgres = AssemblyOf(new PostgresSanfBoxDbContext(
            new DbContextOptionsBuilder<PostgresSanfBoxDbContext>()
                .UseNpgsql("Host=localhost;Database=sanfbox;Username=postgres;Password=postgres")
                .Options));

        Assert.All(sqlServer, name => Assert.DoesNotContain("Postgres", name, StringComparison.Ordinal));
        Assert.All(postgres, name => Assert.DoesNotContain("SqlServer", name, StringComparison.Ordinal));
        Assert.Equal(sqlServer.Count, postgres.Count);
    }

    [Fact]
    public void TheSupplierAuditForeignKeyRefusesToTakeTheTrailWithIt()
    {
        using var context = new SqlServerSanfBoxDbContext(
            new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>()
                .UseSqlServer("Server=localhost;Database=SanfBox;User Id=sa;Password=Your_password123;TrustServerCertificate=True")
                .Options);

        var audit = context.Model.FindEntityType(typeof(SupplierAuditRow));

        Assert.NotNull(audit);
        var foreignKey = Assert.Single(audit!.GetForeignKeys());
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
    }

    [Fact]
    public void BothEnginesGenerateAnAuditForeignKeyThatDoesNotCascade()
    {
        var sqlServer = AuditTable(Script(new SqlServerSanfBoxDbContext(
            new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>()
                .UseSqlServer("Server=localhost;Database=SanfBox;User Id=sa;Password=Your_password123;TrustServerCertificate=True")
                .Options)));
        var postgres = AuditTable(Script(new PostgresSanfBoxDbContext(
            new DbContextOptionsBuilder<PostgresSanfBoxDbContext>()
                .UseNpgsql("Host=localhost;Database=sanfbox;Username=postgres;Password=postgres")
                .Options)));

        Assert.DoesNotContain("CASCADE", sqlServer, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CASCADE", postgres, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("NO ACTION", sqlServer, StringComparison.Ordinal);
        Assert.Contains("RESTRICT", postgres, StringComparison.Ordinal);
    }

    /// <summary>The CREATE TABLE block for the audit table, which is where the generated schema puts its key.</summary>
    private static string AuditTable(string script)
    {
        var lines = script.Split('\n');
        var start = Array.FindIndex(lines, line => line.Contains("CREATE TABLE", StringComparison.Ordinal) && line.Contains("SupplierAudits", StringComparison.Ordinal));
        Assert.True(start >= 0, "no CREATE TABLE for SupplierAudits was generated");

        var block = new List<string>();
        for (var index = start; index < lines.Length; index++)
        {
            block.Add(lines[index]);
            if (lines[index].TrimEnd().EndsWith(");", StringComparison.Ordinal))
            {
                break;
            }
        }

        return string.Join('\n', block);
    }

    [Fact]
    public void EveryMigrationIdFindsItsOwnClassByTheNameItCarries()
    {
        // The database tests derive the table a migration creates from the migration class, by turning the id
        // ("20261216144923_CatalogueSchema") into the class name. If that lookup stopped matching, the upgrade test
        // would quietly find nothing to observe, so the lookup itself is checked here.
        using var context = new SqlServerSanfBoxDbContext(
            new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>()
                .UseSqlServer("Server=localhost;Database=SanfBox;User Id=sa;Password=Your_password123;TrustServerCertificate=True")
                .Options);

        foreach (var id in context.Database.GetMigrations())
        {
            var name = id[(id.IndexOf('_', StringComparison.Ordinal) + 1)..];
            // One class per engine carries each name, so the namespace is part of the lookup - which is exactly how
            // the database tests scope it.
            var matches = typeof(SanfBoxDbContext).Assembly.GetTypes()
                .Where(candidate => typeof(Migration).IsAssignableFrom(candidate) && !candidate.IsAbstract && candidate.Name == name)
                .ToList();

            Assert.Equal(2, matches.Count);
            Assert.Contains(matches, candidate => candidate.Namespace == SqlServerNamespace);
            Assert.Contains(matches, candidate => candidate.Namespace == PostgresNamespace);
        }
    }

    private static string Script(SanfBoxDbContext context)
    {
        using (context)
        {
            return context.Database.GenerateCreateScript();
        }
    }

    private static IReadOnlyList<string> AssemblyOf(SanfBoxDbContext context)
    {
        using (context)
        {
            var migrations = context.GetService<IMigrationsAssembly>();
            return [.. migrations.Migrations.Keys];
        }
    }
}
