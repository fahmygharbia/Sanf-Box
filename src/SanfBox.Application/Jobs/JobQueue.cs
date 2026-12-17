namespace SanfBox.Application.Jobs;

/// <summary>A job as the queue hands it over.</summary>
public sealed record JobRecord(
    string Id,
    string Kind,
    string Source,
    string? AccountId,
    string? Payload,
    string Status,
    string? LeaseOwner,
    DateTimeOffset? LeaseExpiresAt,
    int Attempts,
    int Progress,
    string? LastError);

/// <summary>
/// The durable queue of work. Two properties matter and both are about restarts: a job that was running when a worker died
/// must become available again once its lease expires, and two workers must never hold the same job at once.
/// </summary>
public interface IJobQueue
{
    /// <summary>
    /// Queues a job and answers its id. The account is the person the job belongs to, or null for work the product starts on
    /// its own; every later read of the job is scoped by it.
    /// </summary>
    Task<string> EnqueueAsync(string kind, string source, string? accountId, string? payload, CancellationToken cancellationToken);

    /// <summary>
    /// Claims one named job for this worker. The caller that started the work claims its own job, so the lease rules that
    /// already protect a queued job - renew, complete, fail only by the holder - apply to it from the first moment.
    /// </summary>
    Task<JobRecord?> ClaimAsync(string id, string worker, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the oldest job that is queued, or whose lease has expired, for this worker. Null when there is nothing to do.
    /// The claim is one statement in the database, so two workers asking at the same moment cannot both get it.
    /// </summary>
    Task<JobRecord?> LeaseNextAsync(string worker, DateTimeOffset now, TimeSpan lease, string? kind, CancellationToken cancellationToken);

    Task RenewAsync(string id, string worker, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken);

    Task ReportAsync(string id, string worker, int progress, CancellationToken cancellationToken);

    Task CompleteAsync(string id, string worker, CancellationToken cancellationToken);

    Task FailAsync(string id, string worker, string error, CancellationToken cancellationToken);

    /// <summary>
    /// Stops a job. A queued job has no owner and anyone may stop it; a running job may only be stopped by the worker
    /// holding its lease, because a worker that lost the lease no longer speaks for the job.
    /// </summary>
    Task<bool> CancelAsync(string id, string by, CancellationToken cancellationToken);

    /// <summary>
    /// Puts a cancelled or failed job back in the queue to be picked up again, keeping its attempt count so a job that
    /// keeps failing stays visible. A job that is queued or running is not requeued: it is already somewhere.
    /// </summary>
    Task<bool> RequeueAsync(string id, CancellationToken cancellationToken);

    Task<JobRecord?> FindAsync(string id, CancellationToken cancellationToken);

    /// <summary>The newest jobs, for the screen that shows what is queued, running and finished.</summary>
    Task<IReadOnlyList<JobRecord>> ListAsync(int limit, CancellationToken cancellationToken);
}
