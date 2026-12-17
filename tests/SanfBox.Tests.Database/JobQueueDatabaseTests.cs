using SanfBox.Application.Jobs;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The durable queue, against a real engine. The property that matters is the restart: a worker that dies holding a lease
/// must leave a job that comes back, and two workers must never hold the same job at once. Both are claims about the
/// database, so a test against a dictionary would prove nothing.
/// </summary>
public abstract class JobQueueDatabaseTests : LiveDatabaseTests
{
    private static readonly TimeSpan Lease = TimeSpan.FromMinutes(1);

    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

    private EfJobQueue Queue() => new(Context, TimeProvider.System);

    private EfJobQueue Queue(TimeProvider clock) => new(Context, clock);

    /// <summary>A clock the test moves by hand, so three jobs can be created at three known times.</summary>
    private sealed class ManualClock(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    [Fact]
    public async Task AKindFilteredLeaseLeavesOtherKindsAlone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // The case a worker gets wrong: it takes work it cannot run, the row stays Running for ever, and the job nobody can do
        // is now nobody's. The other kind is queued first, so an unfiltered lease would pick it - which is exactly what the
        // second half asserts, so the filter is proven to be doing the work rather than the ordering.
        var other = await Queue().EnqueueAsync("refresh", "samplechannel", "account-a", payload: null, cancellationToken);
        var build = await Queue().EnqueueAsync("build", "samplechannel", "account-a", payload: null, cancellationToken);

        var leased = await Queue().LeaseNextAsync("worker-build", Now, Lease, "build", cancellationToken);
        Assert.NotNull(leased);
        Assert.Equal(build, leased!.Id);

        var untouched = await Queue().FindAsync(other, cancellationToken);
        Assert.NotNull(untouched);
        Assert.Equal("Queued", untouched!.Status);
        Assert.Null(untouched.LeaseOwner);

        // Without a filter the oldest queued job is taken, so the same two rows behave as they always did.
        var unfiltered = await Queue().LeaseNextAsync("worker-any", Now, Lease, kind: null, cancellationToken);
        Assert.NotNull(unfiltered);
        Assert.Equal(other, unfiltered!.Id);
    }

    [Fact]
    public async Task AQueuedJobIsLeasedByOneWorkerOnly()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await Queue().EnqueueAsync("build", "jokergomla", "account-a", payload: null, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        // Two workers ask at the same moment.
        var claims = await Task.WhenAll(
            Queue().LeaseNextAsync("worker-a", now, Lease, kind: null, cancellationToken),
            Queue().LeaseNextAsync("worker-b", now, Lease, kind: null, cancellationToken));

        var leased = claims.Where(claim => claim is not null).ToList();
        Assert.Single(leased);
        Assert.Equal(id, leased[0]!.Id);
        Assert.Equal(1, leased[0]!.Attempts);
        Assert.Contains(leased[0]!.LeaseOwner, new[] { "worker-a", "worker-b" });
    }

    /// <summary>
    /// The oldest job first, on both engines. Three jobs are created in the order middle, newest, oldest so that creation
    /// order and insertion order differ: an unordered claim would hand them back in whatever order the engine felt like.
    /// </summary>
    [Fact]
    public async Task JobsAreClaimedInTheOrderTheyWereCreated()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero));

        clock.Advance(TimeSpan.FromMinutes(2));
        var middle = await Queue(clock).EnqueueAsync("build", "middle", "account-a", payload: null, cancellationToken);
        clock.Advance(TimeSpan.FromMinutes(2));
        var newest = await Queue(clock).EnqueueAsync("build", "newest", "account-a", payload: null, cancellationToken);
        clock.Advance(TimeSpan.FromMinutes(-3));
        var oldest = await Queue(clock).EnqueueAsync("build", "oldest", "account-a", payload: null, cancellationToken);

        var now = new DateTimeOffset(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);
        var first = await Queue().LeaseNextAsync("worker-a", now, Lease, kind: null, cancellationToken);
        var second = await Queue().LeaseNextAsync("worker-a", now, Lease, kind: null, cancellationToken);
        var third = await Queue().LeaseNextAsync("worker-a", now, Lease, kind: null, cancellationToken);

        Assert.Equal(oldest, first!.Id);
        Assert.Equal(middle, second!.Id);
        Assert.Equal(newest, third!.Id);
    }

    [Fact]
    public async Task AWorkerThatDiesLeavesAJobThatComesBack()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await Queue().EnqueueAsync("build", "jokergomla", "account-a", payload: null, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        var first = await Queue().LeaseNextAsync("worker-a", now, TimeSpan.FromSeconds(1), kind: null, cancellationToken);
        Assert.NotNull(first);

        // Worker-a never completes and never renews: the lease is all that stands between the job and being stuck.
        var afterExpiry = now.AddSeconds(5);
        var recovered = await Queue().LeaseNextAsync("worker-b", afterExpiry, Lease, kind: null, cancellationToken);

        Assert.NotNull(recovered);
        Assert.Equal(id, recovered!.Id);
        Assert.Equal("worker-b", recovered.LeaseOwner);
        Assert.Equal(2, recovered.Attempts);
    }

    [Fact]
    public async Task AWorkerThatLostItsLeaseCannotCloseTheJob()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await Queue().EnqueueAsync("build", "jokergomla", "account-a", payload: null, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        await Queue().LeaseNextAsync("worker-a", now, TimeSpan.FromSeconds(1), kind: null, cancellationToken);
        var takenOver = await Queue().LeaseNextAsync("worker-b", now.AddSeconds(5), Lease, kind: null, cancellationToken);
        Assert.Equal("worker-b", takenOver!.LeaseOwner);

        // The worker that died wakes up late and tries to close a job it no longer holds.
        await Queue().CompleteAsync(id, "worker-a", cancellationToken);

        var job = await Queue().FindAsync(id, cancellationToken);
        Assert.Equal("Running", job!.Status);
        Assert.Equal("worker-b", job.LeaseOwner);
    }

    [Fact]
    public async Task ProgressAndCompletionAreRecordedAndTheLeaseIsReleased()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await Queue().EnqueueAsync("build", "jokergomla", "account-a", payload: null, cancellationToken);

        await Queue().LeaseNextAsync("worker-a", DateTimeOffset.UtcNow, Lease, kind: null, cancellationToken);
        await Queue().ReportAsync(id, "worker-a", 40, cancellationToken);
        await Queue().CompleteAsync(id, "worker-a", cancellationToken);

        var job = await Queue().FindAsync(id, cancellationToken);
        Assert.Equal("Done", job!.Status);
        Assert.Equal(40, job.Progress);
        Assert.Null(job.LeaseOwner);
        Assert.Null(job.LeaseExpiresAt);

        // A completed job is not handed out again.
        Assert.Null(await Queue().LeaseNextAsync("worker-b", DateTimeOffset.UtcNow.AddHours(1), Lease, kind: null, cancellationToken));
    }

    [Fact]
    public async Task AQueuedJobCanBeStoppedByAnyoneAndARunningOneOnlyByItsHolder()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var queued = await Queue().EnqueueAsync("build", "one", "account-a", payload: null, cancellationToken);
        var running = await Queue().EnqueueAsync("build", "two", "account-a", payload: null, cancellationToken);

        Assert.True(await Queue().CancelAsync(queued, "anybody", cancellationToken));
        Assert.Equal("Cancelled", (await Queue().FindAsync(queued, cancellationToken))!.Status);

        await Queue().LeaseNextAsync("worker-a", DateTimeOffset.UtcNow, Lease, kind: null, cancellationToken);

        // A worker that does not hold the lease cannot stop the job.
        Assert.False(await Queue().CancelAsync(running, "worker-b", cancellationToken));
        Assert.Equal("Running", (await Queue().FindAsync(running, cancellationToken))!.Status);

        // The holder can.
        Assert.True(await Queue().CancelAsync(running, "worker-a", cancellationToken));
        var cancelled = await Queue().FindAsync(running, cancellationToken);
        Assert.Equal("Cancelled", cancelled!.Status);
        Assert.Null(cancelled.LeaseOwner);

        // A stopped job is never handed out.
        Assert.Null(await Queue().LeaseNextAsync("worker-c", DateTimeOffset.UtcNow, Lease, kind: null, cancellationToken));
    }

    [Fact]
    public async Task AStoppedJobCanBePutBackAndIsLeasedAgainWithItsAttemptCountKept()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await Queue().EnqueueAsync("build", "one", "account-a", payload: null, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        await Queue().LeaseNextAsync("worker-a", now, Lease, kind: null, cancellationToken);
        await Queue().CancelAsync(id, "worker-a", cancellationToken);

        Assert.True(await Queue().RequeueAsync(id, cancellationToken));

        var resumed = await Queue().LeaseNextAsync("worker-b", now.AddMinutes(1), Lease, kind: null, cancellationToken);
        Assert.Equal(id, resumed!.Id);
        Assert.Equal(2, resumed.Attempts);

        // A job that is already running is not requeued: it is somewhere.
        Assert.False(await Queue().RequeueAsync(id, cancellationToken));
    }

    [Fact]
    public async Task TheNewestJobsAreListedAndTheLimitIsBounded()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var clock = new ManualClock(new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero));

        var first = await Queue(clock).EnqueueAsync("build", "first", "account-a", payload: null, cancellationToken);
        clock.Advance(TimeSpan.FromMinutes(1));
        var second = await Queue(clock).EnqueueAsync("refresh", "second", "account-a", payload: null, cancellationToken);

        var listed = await Queue().ListAsync(10, cancellationToken);
        Assert.Equal([second, first], listed.Select(job => job.Id));

        // A limit of zero or less is a mistake, not an empty screen: the smallest sensible page is one.
        Assert.Single(await Queue().ListAsync(0, cancellationToken));
    }

    [Fact]
    public async Task AFailedJobKeepsItsReason()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await Queue().EnqueueAsync("refresh", "supplier-1", "account-a", payload: null, cancellationToken);

        await Queue().LeaseNextAsync("worker-a", DateTimeOffset.UtcNow, Lease, kind: null, cancellationToken);
        await Queue().FailAsync(id, "worker-a", "the source refused the read", cancellationToken);

        var job = await Queue().FindAsync(id, cancellationToken);
        Assert.Equal("Failed", job!.Status);
        Assert.Equal("the source refused the read", job.LastError);
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerJobQueueTests : JobQueueDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresJobQueueTests : JobQueueDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
