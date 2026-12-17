using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Jobs;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The durable job queue. Claiming a job is one statement the database applies atomically: it takes the oldest job that is
/// queued or whose lease has run out, marks it running for this worker and counts the attempt. Two workers asking at the
/// same moment therefore cannot both get it, and a worker that died without releasing its lease leaves a job that comes
/// back when the lease expires rather than one that is stuck for ever.
/// </summary>
public sealed class EfJobQueue : IJobQueue
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;

    public EfJobQueue(Func<SanfBoxDbContext> contexts, TimeProvider clock)
    {
        _contexts = contexts;
        _clock = clock;
    }

    public async Task<string> EnqueueAsync(string kind, string source, string? accountId, string? payload, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);

        // The same clock the rest of the product reads, so a job's timestamps and a lease's expiry cannot come from two
        // different notions of now.
        var now = _clock.GetUtcNow();
        var id = Guid.NewGuid().ToString("N");
        await using var context = _contexts();

        context.Jobs.Add(new JobRow
        {
            Id = id,
            Kind = kind,
            Source = source ?? string.Empty,
            AccountId = accountId,
            Payload = payload,
            Status = "Queued",
            CreatedAt = now,
            UpdatedAt = now,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return id;
    }

    public async Task<JobRecord?> ClaimAsync(string id, string worker, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentException.ThrowIfNullOrWhiteSpace(worker);

        await using var context = _contexts();

        // One statement, conditional on the job still being queued: two callers claiming the same id cannot both win, and the
        // attempt count is incremented where the claim happens rather than after it.
        var claimed = await context.Jobs
            .Where(job => job.Id == id && job.Status == "Queued")
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(job => job.Status, "Running")
                    .SetProperty(job => job.LeaseOwner, worker)
                    .SetProperty(job => job.LeaseExpiresAt, now + lease)
                    .SetProperty(job => job.Attempts, job => job.Attempts + 1)
                    .SetProperty(job => job.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        if (claimed == 0)
        {
            return null;
        }

        var row = await context.Jobs.AsNoTracking().FirstOrDefaultAsync(job => job.Id == id, cancellationToken).ConfigureAwait(false);
        return row is null ? null : ToRecord(row);
    }

    public async Task<JobRecord?> LeaseNextAsync(string worker, DateTimeOffset now, TimeSpan lease, string? kind, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(worker);

        await using var context = _contexts();
        var expires = now + lease;

        var claimed = await context.Database
            // A null kind is passed as a parameter, not as a missing argument: the SQL asks ({5} IS NULL OR Kind = {5}), so one
            // statement serves both "the oldest job of any kind" and "the oldest job of this kind". The parameter is cast to the
            // column's own type in the SQL because a null parameter with no type is something PostgreSQL refuses to infer
            // (42P08) while SQL Server guesses - so the unfiltered lease, which is most of them, has to carry the type with it.
            .SqlQueryRaw<string>(Claim(context), worker, expires, now, "Queued", "Running", (object?)kind ?? DBNull.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (claimed.Count == 0)
        {
            return null;
        }

        return await FindAsync(claimed[0], cancellationToken).ConfigureAwait(false);
    }

    public async Task RenewAsync(string id, string worker, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken)
    {
        await using var context = _contexts();

        // Only the holder may renew: a worker whose lease expired and was taken over cannot extend somebody else's claim.
        await context.Jobs
            .Where(job => job.Id == id && job.LeaseOwner == worker && job.Status == "Running")
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.LeaseExpiresAt, now + lease)
                    .SetProperty(job => job.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task ReportAsync(string id, string worker, int progress, CancellationToken cancellationToken)
    {
        var bounded = Math.Clamp(progress, 0, 100);
        await using var context = _contexts();

        await context.Jobs
            .Where(job => job.Id == id && job.LeaseOwner == worker && job.Status == "Running")
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Progress, bounded)
                    .SetProperty(job => job.UpdatedAt, _clock.GetUtcNow()),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public Task CompleteAsync(string id, string worker, CancellationToken cancellationToken) =>
        FinishAsync(id, worker, "Done", null, cancellationToken);

    public Task FailAsync(string id, string worker, string error, CancellationToken cancellationToken) =>
        FinishAsync(id, worker, "Failed", error, cancellationToken);

    public async Task<bool> CancelAsync(string id, string by, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        await using var context = _contexts();

        var now = _clock.GetUtcNow();
        var changed = await context.Jobs
            .Where(job => job.Id == id
                && (job.Status == "Queued" || (job.Status == "Running" && job.LeaseOwner == by)))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, "Cancelled")
                    .SetProperty(job => job.LeaseOwner, (string?)null)
                    .SetProperty(job => job.LeaseExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(job => job.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        return changed > 0;
    }

    public async Task<bool> RequeueAsync(string id, CancellationToken cancellationToken)
    {
        await using var context = _contexts();

        var now = _clock.GetUtcNow();
        var changed = await context.Jobs
            .Where(job => job.Id == id && (job.Status == "Cancelled" || job.Status == "Failed"))
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, "Queued")
                    .SetProperty(job => job.LastError, (string?)null)
                    .SetProperty(job => job.LeaseOwner, (string?)null)
                    .SetProperty(job => job.LeaseExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(job => job.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        return changed > 0;
    }

    public async Task<JobRecord?> FindAsync(string id, CancellationToken cancellationToken)
    {
        await using var context = _contexts();

        var row = await context.Jobs.AsNoTracking()
            .FirstOrDefaultAsync(job => job.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToRecord(row);
    }

    public async Task<IReadOnlyList<JobRecord>> ListAsync(int limit, CancellationToken cancellationToken)
    {
        var bounded = Math.Clamp(limit, 1, 500);
        await using var context = _contexts();

        var rows = await context.Jobs.AsNoTracking()
            .OrderByDescending(job => job.CreatedAt)
            .Take(bounded)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(ToRecord)];
    }

    private async Task FinishAsync(string id, string worker, string status, string? error, CancellationToken cancellationToken)
    {
        await using var context = _contexts();

        // A worker that lost its lease may not close the job: whoever holds it now owns the outcome.
        await context.Jobs
            .Where(job => job.Id == id && job.LeaseOwner == worker && job.Status == "Running")
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(job => job.Status, status)
                    .SetProperty(job => job.LastError, error)
                    .SetProperty(job => job.LeaseOwner, (string?)null)
                    .SetProperty(job => job.LeaseExpiresAt, (DateTimeOffset?)null)
                    .SetProperty(job => job.UpdatedAt, _clock.GetUtcNow()),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// The claim, per engine: one statement that takes the oldest queued job or the oldest job whose lease has run out.
    /// </summary>
    private static string Claim(SanfBoxDbContext context)
    {
        var provider = context.Database.ProviderName ?? string.Empty;

        if (provider.Contains("Npgsql", StringComparison.OrdinalIgnoreCase))
        {
            return """
                UPDATE "Jobs" SET "Status" = {4}, "LeaseOwner" = {0}, "LeaseExpiresAt" = {1}, "Attempts" = "Attempts" + 1, "UpdatedAt" = {2}
                WHERE "Id" = (
                    SELECT "Id" FROM "Jobs"
                    WHERE (CAST({5} AS character varying(32)) IS NULL OR "Kind" = CAST({5} AS character varying(32)))
                        AND ("Status" = {3} OR ("Status" = {4} AND "LeaseExpiresAt" < {2}))
                    ORDER BY "CreatedAt"
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED)
                RETURNING "Id" AS "Value"
                """;
        }

        // SQL Server has no ORDER BY on UPDATE, so the oldest row is chosen in a derived table that can order, and the
        // update is applied through it. TOP(1) without ordering would hand back whatever the storage engine found first,
        // which is not the same job on every engine and not the same job twice.
        return """
            UPDATE [Jobs]
            SET [Status] = {4}, [LeaseOwner] = {0}, [LeaseExpiresAt] = {1}, [Attempts] = [Attempts] + 1, [UpdatedAt] = {2}
            OUTPUT INSERTED.[Id] AS [Value]
            FROM (
                SELECT TOP(1) [Id]
                FROM [Jobs] WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE (CAST({5} AS nvarchar(32)) IS NULL OR [Kind] = CAST({5} AS nvarchar(32)))
                    AND ([Status] = {3} OR ([Status] = {4} AND [LeaseExpiresAt] < {2}))
                ORDER BY [CreatedAt]
            ) AS next
            WHERE [Jobs].[Id] = next.[Id]
            """;
    }

    private static JobRecord ToRecord(JobRow row) =>
        new(row.Id, row.Kind, row.Source, row.AccountId, row.Payload, row.Status, row.LeaseOwner, row.LeaseExpiresAt, row.Attempts, row.Progress, row.LastError);
}
