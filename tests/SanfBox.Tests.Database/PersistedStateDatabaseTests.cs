using System.Data.Common;
using Microsoft.EntityFrameworkCore;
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
        Assert.True(all.Count >= 4, "the upgrade path needs a few migrations behind it");
        var older = all[^3];

        await context.Database.EnsureDeletedAsync(cancellationToken);
        await context.Database.MigrateAsync(older, cancellationToken);

        var applied = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        Assert.Equal(all.IndexOf(older) + 1, applied.Count);

        // The table a later migration adds is not there yet, so the upgrade has something real to do.
        await Assert.ThrowsAnyAsync<DbException>(() => context.SupplierAudits.CountAsync(cancellationToken));

        await context.Database.MigrateAsync(cancellationToken);

        var after = (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ToList();
        Assert.Equal(all.Count, after.Count);
        Assert.Equal(0, await context.SupplierAudits.CountAsync(cancellationToken));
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
