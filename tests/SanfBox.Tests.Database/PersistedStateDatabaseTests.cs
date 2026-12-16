using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using SanfBox.Application.Settings;
using SanfBox.Infrastructure.Persistence;
using SanfBox.Infrastructure.Security;

namespace SanfBox.Tests.Database;

/// <summary>
/// What SP-001 and SP-002 could only describe: an older schema upgrading to the current one, and a secret
/// surviving a round trip through the database while the row holds ciphertext and nothing else.
/// </summary>
public abstract class PersistedStateDatabaseTests : LiveDatabaseTests
{
    [Fact]
    public async Task AnOlderSchemaUpgradesToTheCurrentOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var context = Context();

        var all = context.Database.GetMigrations().ToList();
        Assert.True(all.Count >= 2, "an upgrade needs at least two migrations");

        // Derived, not named: find the newest migration that creates a table, and test the step that introduces it.
        // Naming a table here is what broke this test the first time - the catalogue migrations pushed the named
        // table into the "already there" side of the sentinel - and a derived step survives the next migration too.
        var step = Enumerable.Range(1, all.Count - 1)
            .Reverse()
            .Select(index => (Index: index, Created: TablesCreatedBy(all[index])))
            .FirstOrDefault(candidate => candidate.Created.Count > 0);

        if (step.Created is null)
        {
            Assert.Skip("no migration in this assembly creates a table, so there is no schema step to observe");
        }

        var target = all[step.Index];
        var older = all[step.Index - 1];

        await context.Database.EnsureDeletedAsync(cancellationToken);
        await context.Database.MigrateAsync(older, cancellationToken);

        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        Assert.Equal(step.Index, applied.Count);

        var before = await TablesAsync(context, cancellationToken);
        Assert.All(step.Created, table => Assert.DoesNotContain(table, before));

        await context.Database.MigrateAsync(cancellationToken);

        var after = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        Assert.Equal(all.Count, after.Count);
        Assert.Contains(target, after);

        var upgraded = await TablesAsync(context, cancellationToken);
        // The tables that migration introduces are there, and nothing the older schema had was lost on the way.
        Assert.All(step.Created, table => Assert.Contains(table, upgraded));
        Assert.All(before, table => Assert.Contains(table, upgraded));
    }

    /// <summary>The tables one migration creates, read from the migration itself rather than from a list in the test.</summary>
    private List<string> TablesCreatedBy(string migrationId)
    {
        var name = migrationId[(migrationId.IndexOf('_', StringComparison.Ordinal) + 1)..];
        var type = typeof(SanfBoxDbContext).Assembly.GetTypes()
            .FirstOrDefault(candidate =>
                typeof(Migration).IsAssignableFrom(candidate)
                && !candidate.IsAbstract
                && string.Equals(candidate.Name, name, StringComparison.Ordinal)
                && candidate.Namespace is { } space
                && space.EndsWith(Engine, StringComparison.Ordinal));

        if (type is null)
        {
            return [];
        }

        var migration = (Migration)Activator.CreateInstance(type)!;
        return [.. migration.UpOperations.OfType<CreateTableOperation>().Select(operation => operation.Name)];
    }

    /// <summary>The base tables that actually exist, asked of the database rather than of the model.</summary>
    private static async Task<List<string>> TablesAsync(SanfBoxDbContext context, CancellationToken cancellationToken)
    {
        var connection = context.Database.GetDbConnection();
        await context.Database.OpenConnectionAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT table_name FROM information_schema.tables WHERE table_type = 'BASE TABLE'";

        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    [Fact]
    public async Task AProviderSecretRoundTripsAndTheRowHoldsNoPlainText()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        const string secret = "AIzaSyD-round-trip-through-a-real-database";

        var store = new EfProviderCredentialStore(
            Context,
            CredentialCipher.FromBase64(Convert.ToBase64String(new byte[32])),
            TimeProvider.System);

        await store.SaveAsync("gemini", secret, cancellationToken);

        Assert.Equal(secret, await store.SecretAsync("gemini", cancellationToken));

        await using var context = Context();
        var row = await context.Credentials.SingleAsync(row => row.Provider == "gemini", cancellationToken);
        Assert.DoesNotContain(secret, row.CipherText, StringComparison.Ordinal);
        Assert.False(string.IsNullOrWhiteSpace(row.MaskedTail));

        // The same key opens it again through a different context, which is what a restart does.
        var reopened = new EfProviderCredentialStore(
            Context,
            CredentialCipher.FromBase64(Convert.ToBase64String(new byte[32])),
            TimeProvider.System);
        Assert.Equal(secret, await reopened.SecretAsync("gemini", cancellationToken));
    }

    [Fact]
    public async Task AnAppSettingSurvivesARestart()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var first = new EfAppSettingsStore(Context, TimeProvider.System);
        await first.SaveAsync(new AppSettings(250, CountEmptySearches: true, LocalOnly: false, GeminiEnabled: true, CloudflareEnabled: false), cancellationToken);

        // A different store over a different context: the row is what a restart reads, not memory.
        var afterRestart = new EfAppSettingsStore(Context, TimeProvider.System);
        var settings = await afterRestart.ReadAsync(cancellationToken);

        Assert.Equal(250, settings.TableSampleSize);
        Assert.True(settings.CountEmptySearches);
        Assert.False(settings.LocalOnly);
        Assert.False(settings.CloudflareEnabled);
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerPersistedStateTests : PersistedStateDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresPersistedStateTests : PersistedStateDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
