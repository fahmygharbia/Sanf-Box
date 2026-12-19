using Microsoft.Extensions.Logging.Abstractions;
using SanfBox.Api;
using SanfBox.Application.Jobs;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The worker over the queue: it asks for its own kind of work, runs what it leased, and settles the job with the sentence the
/// build produced. The queue itself - two workers, an expired lease - is proven against a real database in the Database job;
/// this is the part that decides what to ask for and what to record.
/// </summary>
public sealed class BuildWorkerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

    private static JobRecord Job(string id = "job-1", string kind = "build") =>
        new(id, kind, "samplechannel", "account-a", "{}", "Queued", null, null, 0, 0, null);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            new NoTimer();

        private sealed class NoTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose()
            {
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class Queue : IJobQueue
    {
        public List<string?> Kinds { get; } = [];

        public List<string> Completed { get; } = [];

        public List<(string Id, string Error)> Failed { get; } = [];

        public JobRecord? Next { get; init; }

        public Task<string> EnqueueAsync(string kind, string source, string? accountId, string? payload, CancellationToken cancellationToken) =>
            Task.FromResult("job-1");

        public Task<JobRecord?> ClaimAsync(string id, string worker, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken) =>
            Task.FromResult<JobRecord?>(null);

        public Task<JobRecord?> LeaseNextAsync(string worker, DateTimeOffset now, TimeSpan lease, string? kind, CancellationToken cancellationToken)
        {
            Kinds.Add(kind);
            return Task.FromResult(Next);
        }

        public Task RenewAsync(string id, string worker, DateTimeOffset now, TimeSpan lease, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task ReportAsync(string id, string worker, int progress, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CompleteAsync(string id, string worker, CancellationToken cancellationToken)
        {
            Completed.Add(id);
            return Task.CompletedTask;
        }

        public Task FailAsync(string id, string worker, string error, CancellationToken cancellationToken)
        {
            Failed.Add((id, error));
            return Task.CompletedTask;
        }

        public Task<bool> CancelAsync(string id, string by, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<bool> RequeueAsync(string id, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<JobRecord?> FindAsync(string id, CancellationToken cancellationToken) => Task.FromResult<JobRecord?>(null);

        public Task<IReadOnlyList<JobRecord>> ListAsync(int limit, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<JobRecord>>([]);
    }

    [Fact]
    public async Task AJobThatWorkedIsCompleted()
    {
        var queue = new Queue { Next = Job() };
        var ran = new List<string>();
        var worker = new BuildWorker(queue, (job, _) => { ran.Add(job.Id); return Task.FromResult<string?>(null); }, new Clock(), NullLogger<BuildWorker>.Instance);

        await worker.RunAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Equal(["job-1"], ran);
        Assert.Equal(["job-1"], queue.Completed);
        Assert.Empty(queue.Failed);
    }

    [Fact]
    public async Task AJobThatFailedKeepsTheBuildsOwnSentence()
    {
        var queue = new Queue();
        var worker = new BuildWorker(queue, (_, _) => Task.FromResult<string?>("المصدر مردش"), new Clock(), NullLogger<BuildWorker>.Instance);

        await worker.RunAsync(Job(), TestContext.Current.CancellationToken);

        Assert.Equal(("job-1", "المصدر مردش"), Assert.Single(queue.Failed));
        Assert.Empty(queue.Completed);
    }

    [Fact]
    public async Task AThrowingBuildIsRecordedRatherThanCrashingTheWorker()
    {
        var queue = new Queue();
        var worker = new BuildWorker(queue, (_, _) => throw new InvalidOperationException("boom"), new Clock(), NullLogger<BuildWorker>.Instance);

        await worker.RunAsync(Job(), TestContext.Current.CancellationToken);

        var recorded = Assert.Single(queue.Failed);
        Assert.Contains("boom", recorded.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRunnerStopsABuildWhenTheCancelRouteCancelsIt()
    {
        // The linking itself, at the place it happens: the cancel route calls the registry, and the token a worker-held build
        // runs under has to be that registry's token, or cancelling a worker-held build would silently do nothing.
        var registry = new SanfBox.Api.BuildProgressRegistry(new Clock());
        var runner = new SanfBox.Api.BuildJobRunner(
            new EmptyScopes(),
            registry,
            NullLogger<SanfBox.Api.BuildJobRunner>.Instance);

        using var linked = runner.Linked("job-1", CancellationToken.None);
        Assert.False(linked.IsCancellationRequested);

        Assert.True(registry.Cancel("job-1"));
        Assert.True(linked.IsCancellationRequested);
    }

    /// <summary>A scope factory that is never used: the linking test must not need a build to prove the token.</summary>
    private sealed class EmptyScopes : Microsoft.Extensions.DependencyInjection.IServiceScopeFactory
    {
        public Microsoft.Extensions.DependencyInjection.IServiceScope CreateScope() =>
            throw new InvalidOperationException("no scope is needed to link a token");
    }

    [Fact]
    public async Task ACancelledBuildIsRecordedRatherThanLeftRunning()
    {
        // What the worker must not do is leave a cancelled build looking alive. The registry's cancel is what the cancel route
        // calls, so this drives that: the runner waits on the build's own token, the cancel arrives, and the job ends up failed
        // with the sentence the build writes when it is stopped - not completed, and not still running.
        var queue = new Queue();
        var registry = new SanfBox.Api.BuildProgressRegistry(new Clock());
        var job = Job();

        registry.Start(job.Id, "account-a");
        var buildToken = registry.Token(job.Id);

        // The build says when it has started rather than the test guessing: a fixed sleep is long enough on an idle machine
        // and too short on a loaded one, which makes a failure that names the machine instead of the code.
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker = new BuildWorker(
            queue,
            async (leased, _) =>
            {
                try
                {
                    started.TrySetResult();
                    await Task.Delay(Timeout.InfiniteTimeSpan, buildToken);
                    return null;
                }
                catch (OperationCanceledException)
                {
                    return "البناء اتلغى";
                }
            },
            new Clock(),
            NullLogger<BuildWorker>.Instance);

        var running = worker.RunAsync(job, TestContext.Current.CancellationToken);

        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(registry.Cancel(job.Id));

        await running;

        var recorded = Assert.Single(queue.Failed);
        Assert.Equal("job-1", recorded.Id);
        Assert.Equal("البناء اتلغى", recorded.Error);
        Assert.Empty(queue.Completed);
    }

    [Fact]
    public async Task TheWorkerAsksForItsOwnKindOnly()
    {
        // A build worker that leases whatever is oldest would take work it cannot do, so the kind travels with the claim.
        var queue = new Queue { Next = null };
        var worker = new BuildWorker(queue, (_, _) => Task.FromResult<string?>(null), new Clock(), NullLogger<BuildWorker>.Instance);

        await worker.StartAsync(TestContext.Current.CancellationToken);

        // The worker's loop is the thing being observed, so the test waits for the claim it makes rather than for a
        // number of milliseconds that happens to be enough on this machine.
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (queue.Kinds.Count == 0 && DateTime.UtcNow < deadline)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await worker.StopAsync(TestContext.Current.CancellationToken);

        Assert.NotEmpty(queue.Kinds);
        Assert.All(queue.Kinds, kind => Assert.Equal("build", kind));
    }
}
