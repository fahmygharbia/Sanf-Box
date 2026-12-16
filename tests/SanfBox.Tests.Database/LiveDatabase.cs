using Microsoft.EntityFrameworkCore;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The tests in this project need a database that really exists. CI starts one for each engine and passes its
/// connection string here; on a machine without one they skip and say which variable to set. The guard test
/// below turns that skip into a failure in CI, so a pipeline where the service never came up cannot report green.
/// </summary>
public static class LiveDatabase
{
    public const string SqlServerVariable = "SANF_TEST_SQLSERVER";
    public const string PostgresVariable = "SANF_TEST_POSTGRES";

    public static bool Required => Environment.GetEnvironmentVariable("SANF_REQUIRE_LIVE_DB") == "1";

    public static string SqlServer() => Connection(SqlServerVariable);

    public static string Postgres() => Connection(PostgresVariable);

    private static string Connection(string variable)
    {
        var value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrWhiteSpace(value))
        {
            if (Required)
            {
                Assert.Fail($"{variable} is not set and SANF_REQUIRE_LIVE_DB=1: this run is supposed to have a database.");
            }

            Assert.Skip($"no live database: set {variable} to a connection string, or SANF_REQUIRE_LIVE_DB=1 to require one");
        }

        return value!;
    }
}

/// <summary>One engine's context, pointed at the database this project is allowed to reset.</summary>
public abstract class LiveDatabaseTests : IAsyncLifetime
{
    private string _connection = string.Empty;

    /// <summary>The engine under test.</summary>
    protected abstract string Engine { get; }

    /// <summary>True when this engine's variable is set, so the test can decide to skip before building anything.</summary>
    protected abstract string ConnectionString { get; }

    protected SanfBoxDbContext Context()
    {
        if (Engine == "SqlServer")
        {
            var sqlServer = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
            return new SqlServerSanfBoxDbContext(sqlServer);
        }

        var postgres = new DbContextOptionsBuilder<PostgresSanfBoxDbContext>().UseNpgsql(_connection).Options;
        return new PostgresSanfBoxDbContext(postgres);
    }

    /// <summary>Every migration from empty. This is the check that a fresh deployment can actually be created.</summary>
    public async ValueTask InitializeAsync()
    {
        _connection = ConnectionString;

        await using var context = Context();
        await context.Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        await context.Database.MigrateAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (string.IsNullOrWhiteSpace(_connection))
        {
            return;
        }

        await using var context = Context();
        await context.Database.EnsureDeletedAsync(CancellationToken.None);
    }
}
