using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Building;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The durable spend ceiling: the increment has to be atomic in the database, because two calls are allowed in flight
/// and both of them record when they finish. This runs against the real store and the real engine - the in-memory
/// store cannot show a lost update, so a test against it would pass whatever the store did.
/// </summary>
public abstract class ProviderUsageDatabaseTests : LiveDatabaseTests
{
    private static readonly DateOnly Day = new(2026, 12, 17);

    private EfProviderUsageStore Store() => new(Context, TimeProvider.System);

    private static ProviderCall Call(string model) => new("gemini", DateTimeOffset.UtcNow, "ok") { Model = model };

    [Fact]
    public async Task ConcurrentRecordingsAllLandInTheCount()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Eight completions at once on an empty day: the shape that lost updates and that made two first-calls-of-the-day
        // collide on the insert. Two models, because the model must not split the provider's count.
        var recordings = Enumerable.Range(0, 8)
            .Select(index => Store().RecordAsync(Call(index % 2 == 0 ? "gemini-2.5-flash" : "gemini-2.5-pro"), Day, cancellationToken))
            .ToList();

        await Task.WhenAll(recordings);

        var counts = await Store().CountsAsync(Day, cancellationToken);
        Assert.True(counts.ContainsKey("gemini"), "the day should have a count for the provider that was called");
        Assert.Equal(8, counts["gemini"]);

        // The count and the record are written together, so they cannot disagree: one row per allowed call.
        await using var context = Context();
        var recorded = await context.ProviderCalls.CountAsync(row => row.Provider == "gemini", cancellationToken);
        Assert.Equal(8, recorded);
    }

    [Fact]
    public async Task ARestartReadsTheCountItWrote()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Store().RecordAsync(Call("gemini-2.5-flash"), Day, cancellationToken);
        await Store().RecordAsync(Call("gemini-2.5-flash"), Day, cancellationToken);

        // A new store over a new context is what a restart sees: the number comes from the row, not from memory.
        var counts = await Store().CountsAsync(Day, cancellationToken);
        Assert.Equal(2, counts["gemini"]);

        // And a different day starts from nothing rather than carrying the count over.
        var tomorrow = await Store().CountsAsync(Day.AddDays(1), cancellationToken);
        Assert.False(tomorrow.ContainsKey("gemini"));
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerProviderUsageTests : ProviderUsageDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresProviderUsageTests : ProviderUsageDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
