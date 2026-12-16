using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Building;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The day's counts and the record of allowed calls, in the product's own database. One row per provider per UTC day is
/// incremented with the call record in the same unit of work, so the count and the record cannot disagree after a crash.
/// </summary>
public sealed class EfProviderUsageStore : IProviderUsageStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;

    public EfProviderUsageStore(Func<SanfBoxDbContext> contexts, TimeProvider clock)
    {
        _contexts = contexts;
        _clock = clock;
    }

    public async Task<IReadOnlyDictionary<string, int>> CountsAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var key = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await using var context = _contexts();

        return await context.ProviderUsage
            .Where(row => row.Day == key)
            .ToDictionaryAsync(row => row.Provider, row => row.Calls, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task RecordAsync(ProviderCall call, DateOnly day, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);

        var key = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

        // Two calls are allowed in flight, so two recordings can finish at once. A read-then-write here would let both
        // see the same count and both write the same increment - the ceiling would then be as good as the last writer,
        // and after a restart the day would undercount. The increment is therefore one statement the database applies
        // atomically, and the call record commits in the same transaction so the count and the record cannot disagree.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await RecordOnceAsync(call, key, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (Exception failure) when (attempt < 4 && IsTransient(failure))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(20 * attempt), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private async Task RecordOnceAsync(ProviderCall call, string key, CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await context.Database.ExecuteSqlRawAsync(AddOne(context), new object[] { call.Provider, key }, cancellationToken)
            .ConfigureAwait(false);

        context.ProviderCalls.Add(new ProviderCallRow
        {
            Id = Guid.NewGuid().ToString("N"),
            Provider = call.Provider,
            Day = key,
            At = call.At,
            Outcome = call.Outcome,
            Model = call.Model,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The increment for this engine: one statement that either adds to the row or creates it at one. A duplicate key
    /// from two first-calls-of-the-day arriving together is caught inside the statement and turned into the increment,
    /// because that collision is the expected outcome of a race, not an error to report.
    /// </summary>
    private static string AddOne(SanfBoxDbContext context)
    {
        var provider = context.Database.ProviderName ?? string.Empty;

        if (provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
        {
            return """
                INSERT INTO "ProviderUsage" ("Provider", "Day", "Calls") VALUES ({0}, {1}, 1)
                ON CONFLICT ("Provider", "Day") DO UPDATE SET "Calls" = "ProviderUsage"."Calls" + 1
                """;
        }

        return """
            UPDATE [ProviderUsage] SET [Calls] = [Calls] + 1 WHERE [Provider] = {0} AND [Day] = {1};
            IF @@ROWCOUNT = 0
            BEGIN
                BEGIN TRY
                    INSERT INTO [ProviderUsage] ([Provider], [Day], [Calls]) VALUES ({0}, {1}, 1);
                END TRY
                BEGIN CATCH
                    IF ERROR_NUMBER() IN (2601, 2627)
                        UPDATE [ProviderUsage] SET [Calls] = [Calls] + 1 WHERE [Provider] = {0} AND [Day] = {1};
                    ELSE THROW;
                END CATCH
            END
            """;
    }

    /// <summary>A deadlock or a lost race on commit is retried whole; anything else is the caller's to see.</summary>
    private static bool IsTransient(Exception failure)
    {
        for (var error = failure; error is not null; error = error.InnerException)
        {
            switch (error)
            {
                case Microsoft.Data.SqlClient.SqlException sql when sql.Number is 1205 or 2601 or 2627:
                    return true;
                case Npgsql.NpgsqlException postgres when postgres.IsTransient || postgres.InnerException is Npgsql.PostgresException { SqlState: "23505" or "40001" }:
                    return true;
                case Npgsql.PostgresException { SqlState: "23505" or "40001" }:
                    return true;
            }
        }

        return false;
    }
}
