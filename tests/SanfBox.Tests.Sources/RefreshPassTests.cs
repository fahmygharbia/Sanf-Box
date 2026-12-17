using SanfBox.Application.Jobs;
using SanfBox.Application.Ports;
using SanfBox.Application.Refresh;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The one pass behind both the admin route and the background worker. What matters here is that the whole set is planned
/// before anything is fetched - so the run's ceiling accumulates, the backoff and the pause are reachable - and that a failed
/// fetch is counted as a failure rather than as a refresh.
/// </summary>
public sealed class RefreshPassTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 2, 0, 0, TimeSpan.Zero);

    private static ChannelHandle Handle(string value) =>
        ChannelHandle.TryCreate(value, out var handle, out _) ? handle : throw new InvalidOperationException();

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Memory : IContentCache
    {
        public Dictionary<string, CachedEntry> Entries { get; } = new(StringComparer.Ordinal);

        public Task<CachedEntry?> FindAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult(Entries.TryGetValue(id, out var entry) ? entry : null);

        public Task SaveAsync(CachedEntry entry, CancellationToken cancellationToken)
        {
            Entries[entry.Id] = entry;
            return Task.CompletedTask;
        }

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        {
            var gone = Entries.Where(pair => pair.Value.ObservedAt < cutoff).Select(pair => pair.Key).ToList();
            foreach (var key in gone)
            {
                Entries.Remove(key);
            }

            return Task.FromResult(gone.Count);
        }

        public Task<int> DeleteForAccountAsync(string account, CancellationToken cancellationToken)
        {
            var gone = Entries.Where(pair => pair.Value.Account == account).Select(pair => pair.Key).ToList();
            foreach (var key in gone)
            {
                Entries.Remove(key);
            }

            return Task.FromResult(gone.Count);
        }

        public Task<int> CountObservedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult(Entries.Values.Count(entry => entry.ObservedAt >= since && entry.Kind == CacheKind.Observations));
    }

    private sealed class Stub : IChannelSource
    {
        private readonly HashSet<string> _fail;

        public Stub(params string[] fail) => _fail = new HashSet<string>(fail, StringComparer.Ordinal);

        public List<string> Reads { get; } = [];

        public string Name => "stub";

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(handle, "متجر", "", [], null, null)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            ChannelReadState state,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Reads.Add(handle.Value);
            if (_fail.Contains(handle.Value))
            {
                throw new InvalidOperationException("the source refused the read");
            }

            state.Notice = SourceNotice.Complete(pages: 1, products: 1, pageCap: 20);
            yield return new ChannelPost(handle, 1, Now.AddDays(-1), "شامبو", []);
            await Task.Yield();
        }
    }

    private static (RefreshPass Pass, Stub Source, Memory Store) Build(bool enabled, int perRun, params string[] fail)
    {
        var store = new Memory();
        var source = new Stub(fail);
        var cache = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        var rules = new SourceRefreshRules(new RefreshPolicy(TimeSpan.FromHours(12), perRun, 100), FailureBackoff.Default);
        var work = new RefreshWork(cache, rules, new Clock());
        var runner = new RefreshRunner(cache, new SingleFlight(), new Clock());
        var options = new RefreshOptions { Enabled = enabled };

        return (
            new RefreshPass(work, runner, new ChannelReading(source), cache, options, new Clock()),
            source,
            store);
    }

    private static Task<RefreshReport> Run(RefreshPass pass, IReadOnlyList<RefreshTarget> targets, int refreshesToday = 0) =>
        pass.RunAsync(targets, "account-1", refreshesToday, "pack", "v1", "30d", "local", TestContext.Current.CancellationToken);

    private static RefreshTarget Target(string value, bool paused = false, int failures = 0, DateTimeOffset? failedAt = null) =>
        new(Handle(value), ChannelPostWindow.LastYear(Now), paused, failures, failedAt);

    [Fact]
    public async Task WithTheSwitchOffNothingIsReadAtAll()
    {
        var (pass, source, store) = Build(enabled: false, perRun: 20);

        var report = await Run(pass, [Target("shopa")]);

        Assert.Empty(source.Reads);
        Assert.Empty(store.Entries);
        Assert.False(report.Enabled);
        Assert.Equal(SourceRefresh.Disabled, Assert.Single(report.Sources).Decision);
    }

    /// <summary>
    /// Three sources due at once with a run ceiling of one: the ceiling has to accumulate across the set, or it is decorative.
    /// </summary>
    [Fact]
    public async Task ARunCeilingOfOneFetchesOnceAndReportsTheRestOverBudget()
    {
        var (pass, source, _) = Build(enabled: true, perRun: 1);

        var report = await Run(pass, [Target("shopa"), Target("shopb"), Target("shopc")]);

        Assert.Single(source.Reads);
        Assert.Equal(1, report.Refreshed);
        Assert.Equal(2, report.Sources.Count(item => item.Decision == SourceRefresh.OverBudget));
    }

    [Fact]
    public async Task ATargetInsideItsBackoffWaits()
    {
        var (pass, source, _) = Build(enabled: true, perRun: 20);

        var report = await Run(pass, [Target("flakyshop", failures: 2, failedAt: Now.AddMinutes(-9))]);

        Assert.Empty(source.Reads);
        var item = Assert.Single(report.Sources);
        Assert.Equal(SourceRefresh.WaitingForRetry, item.Decision);
        Assert.Equal(Now.AddMinutes(1), item.RetryAt);
    }

    [Fact]
    public async Task APausedTargetIsNeverRead()
    {
        var (pass, source, _) = Build(enabled: true, perRun: 20);

        var report = await Run(pass, [Target("offshop", paused: true)]);

        Assert.Empty(source.Reads);
        Assert.Equal(SourceRefresh.Paused, Assert.Single(report.Sources).Decision);
    }

    [Fact]
    public async Task AFailedFetchIsCountedAsAFailureNotAsARefresh()
    {
        var (pass, _, store) = Build(enabled: true, perRun: 20, fail: "brokenshop");

        var report = await Run(pass, [Target("brokenshop"), Target("fineshop")]);

        Assert.True(
            report.Refreshed == 1 && report.Failed == 1,
            "refreshed " + report.Refreshed + ", failed " + report.Failed + ": "
                + string.Join(" | ", report.Sources.Select(item => item.Source + "=" + item.Decision + "/" + (item.Stored ? "stored" : "not-stored") + "/" + (item.Reason ?? "-"))));
        Assert.Contains(report.Sources, item => item.Reason is { Length: > 0 } && item.Reason!.Contains("فشلت القراءة", StringComparison.Ordinal));
        // Only the source that came back is stored as a reading; the failure is recorded as a failure, not as a reading.
        Assert.Single(store.Entries.Values, entry => entry.Kind == CacheKind.Observations);
        Assert.Single(store.Entries.Values, entry => entry.Kind == CacheKind.Failure);
    }

    /// <summary>
    /// The failure the runner records is what the next pass plans from: the target arrives with no failure state, and the
    /// source still waits instead of being read again immediately. Without this the backoff exists in the policy and is
    /// unreachable in the product.
    /// </summary>
    [Fact]
    public async Task AFailureRecordedByOnePassMakesTheNextPassWaitWithoutTheTargetSayingSo()
    {
        var (pass, source, _) = Build(enabled: true, perRun: 20, fail: "flakyshop");

        var first = await Run(pass, [Target("flakyshop")]);
        Assert.Equal(1, first.Failed);

        var second = await Run(pass, [Target("flakyshop")]);

        Assert.Single(source.Reads);
        var item = Assert.Single(second.Sources);
        Assert.Equal(SourceRefresh.WaitingForRetry, item.Decision);
        Assert.NotNull(item.RetryAt);
    }

    /// <summary>The record counts up, a success sets it back to zero, and neither is a read for the day's ceiling.</summary>
    [Fact]
    public async Task AFailureIsCountedUpASuccessSetsItBackToZeroAndNeitherCountsAsARead()
    {
        var cache = new ReadingCache(new Memory(), FreshnessPolicy.Default, new Clock());
        var ct = TestContext.Current.CancellationToken;

        Assert.Null(await cache.ReadFailureAsync("shopa", "account-1", "pack", "v1", "30d", "local", ct));

        await cache.RecordFailureAsync("shopa", "account-1", "pack", "v1", "30d", "local", "انتهت المدة", ct);
        var second = await cache.RecordFailureAsync("shopa", "account-1", "pack", "v1", "30d", "local", "انتهت المدة", ct);

        Assert.Equal(2, second.ConsecutiveFailures);
        Assert.Equal("انتهت المدة", second.Reason);
        // A failure is not a read: it must not spend the day's ceiling.
        Assert.Equal(0, await cache.ReadsSinceAsync(Now.AddDays(-1), ct));

        await cache.ClearFailureAsync("shopa", "account-1", "pack", "v1", "30d", "local", ct);

        var cleared = await cache.ReadFailureAsync("shopa", "account-1", "pack", "v1", "30d", "local", ct);
        Assert.NotNull(cleared);
        Assert.Equal(0, cleared.ConsecutiveFailures);
    }

    [Fact]
    public async Task TheDaysCeilingIsCountedFromTheReadsAlreadyMade()
    {
        var (pass, source, _) = Build(enabled: true, perRun: 20);

        var report = await Run(pass, [Target("shopa")], refreshesToday: 100);

        Assert.Empty(source.Reads);
        Assert.Equal(SourceRefresh.OverBudget, Assert.Single(report.Sources).Decision);
    }

    [Fact]
    public async Task AnOldReadingIsRemovedByTheSamePassAndCounted()
    {
        var (pass, _, store) = Build(enabled: true, perRun: 20);
        await store.SaveAsync(
            new CachedEntry("old-key", CacheKind.Observations, "old", "account-1", "{}", Now.AddDays(-90), Now.AddDays(-90)),
            TestContext.Current.CancellationToken);

        var report = await Run(pass, [Target("shopa")]);

        Assert.Equal(1, report.Cleaned);
        Assert.Null(await store.FindAsync("old-key", TestContext.Current.CancellationToken));
    }
}
