using System.Collections.Concurrent;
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

    /// <summary>
    /// A clock that moves five seconds on every timestamp it hands out, so the duration of a read is exactly five seconds and
    /// the test asserts a number the implementation has to compute rather than one it could be written to return.
    /// </summary>
    private sealed class Ticking : TimeProvider
    {
        private long _ticks;

        public override DateTimeOffset GetUtcNow() => Now;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _ticks += TimeSpan.TicksPerSecond * 5;
    }



    /// <summary>
    /// The cache as a store the tests can inspect. It is concurrent on purpose: two passes run against it at once in the
    /// concurrency tests, and a plain dictionary would let a test pass by luck.
    /// </summary>
    private sealed class Memory : IContentCache
    {
        public ConcurrentDictionary<string, CachedEntry> Entries { get; } = new(StringComparer.Ordinal);

        private int _writes;

        /// <summary>How many times anything was written. A joined read must not write at all.</summary>
        public int Writes => Volatile.Read(ref _writes);

        public Task<CachedEntry?> FindAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult(Entries.TryGetValue(id, out var entry) ? entry : null);

        public Task SaveAsync(CachedEntry entry, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _writes);
            Entries[entry.Id] = entry;
            return Task.CompletedTask;
        }

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        {
            var gone = Entries.Where(pair => pair.Value.ObservedAt < cutoff).Select(pair => pair.Key).ToList();
            foreach (var key in gone)
            {
                Entries.TryRemove(key, out _);
            }

            return Task.FromResult(gone.Count);
        }

        public Task<int> DeleteForAccountAsync(string account, CancellationToken cancellationToken)
        {
            var gone = Entries.Where(pair => pair.Value.Account == account).Select(pair => pair.Key).ToList();
            foreach (var key in gone)
            {
                Entries.TryRemove(key, out _);
            }

            return Task.FromResult(gone.Count);
        }

        public Task<int> CountObservedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult(Entries.Values.Count(entry => entry.ObservedAt >= since && entry.Kind == CacheKind.Observations));
    }

    private sealed class Stub : IChannelSource
    {
        private readonly HashSet<string> _fail;
        private readonly List<string> _reads = [];
        private readonly Lock _gate = new();

        public Stub(params string[] fail) => _fail = new HashSet<string>(fail, StringComparer.Ordinal);

        /// <summary>Adds a source that refuses to be read.</summary>
        public void Fail(string value)
        {
            lock (_gate)
            {
                _fail.Add(value);
            }
        }

        /// <summary>Every read, in order, safe to take from two passes at once.</summary>
        public IReadOnlyList<string> Reads
        {
            get
            {
                lock (_gate)
                {
                    return [.. _reads];
                }
            }
        }

        /// <summary>How long a read takes. Only the concurrency test needs it: without it two passes cannot overlap.</summary>
        public TimeSpan Delay { get; init; }


        public string Name => "stub";

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(handle, "متجر", "", [], null, null)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            ChannelReadState state,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                _reads.Add(handle.Value);
            }

            // The delay comes first so a test that runs two passes at once really overlaps them, whether the read then
            // succeeds or fails: a failure that throws before the delay would finish before the second pass ever planned.
            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay);
            }
            else
            {
                await Task.Yield();
            }

            if (_fail.Contains(handle.Value))
            {
                throw new InvalidOperationException("the source refused the read");
            }

            state.Notice = SourceNotice.Complete(pages: 1, products: 1, pageCap: 20);
            yield return new ChannelPost(handle, 1, Now.AddDays(-1), "شامبو", []);
        }
    }

    private static (RefreshPass Pass, Stub Source, Memory Store) Build(bool enabled, int perRun, int perDay = 100, params string[] fail)
    {
        var store = new Memory();
        var source = new Stub(fail);

        return (PassOver(store, source, enabled, perRun, perDay), source, store);
    }

    /// <summary>
    /// One pass over a given store: what a second path into the pass would hold. Two of these over one store are the route
    /// and the worker, and anything the first records the second must plan from.
    /// </summary>
    private static RefreshPass PassOver(
        Memory store,
        Stub source,
        bool enabled = true,
        int perRun = 20,
        int perDay = 100,
        TimeProvider? clock = null,
        SingleFlight? flight = null)
    {
        clock ??= new Clock();
        var cache = new ReadingCache(store, FreshnessPolicy.Default, clock);
        var rules = new SourceRefreshRules(new RefreshPolicy(TimeSpan.FromHours(12), perRun, perDay), FailureBackoff.Default);
        var work = new RefreshWork(cache, rules, clock);
        var runner = new RefreshRunner(cache, flight ?? new SingleFlight(), clock);
        var options = new RefreshOptions { Enabled = enabled };

        return new RefreshPass(work, runner, new ChannelReading(source), cache, options, clock);
    }

    private static Task<RefreshReport> Run(RefreshPass pass, IReadOnlyList<RefreshTarget> targets, int refreshesToday = 0) =>
        pass.RunAsync(targets, RefreshIdentity.Directory, refreshesToday, TestContext.Current.CancellationToken);

    /// <summary>A pass run the way the product runs it: through the one entry point both the route and the worker use.</summary>
    private static Task<RefreshReport> RunLikeTheProduct(RefreshPass pass, ReadingCache reads, IReadOnlyList<RefreshTarget> targets) =>
        RefreshRun.NowAsync(pass, reads, targets, Now, TestContext.Current.CancellationToken);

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

    /// <summary>
    /// The two paths into a pass - the admin route and the worker - must be one path as far as the cache is concerned. A
    /// failure recorded by one is the backoff the other plans from, and a reading stored by one spends the other's day.
    /// Before this, each passed its own account ("on-demand" and "scheduled"), the account is part of the cache key, and
    /// neither could see the other at all.
    /// </summary>
    [Fact]
    public async Task WhatOnePathRecordsTheOtherPathPlansFrom()
    {
        // Two passes over one store: the route's and the worker's, each with its own cache object, as the product has them.
        var store = new Memory();
        var source = new Stub("flakyshop");
        var reads = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        var routePass = PassOver(store, source);
        var workerPass = PassOver(store, source);

        var route = await RunLikeTheProduct(routePass, reads, [Target("flakyshop")]);
        Assert.Equal(1, route.Failed);

        // The worker's pass, with a target that says nothing about failures: it must still wait.
        var worker = await RunLikeTheProduct(workerPass, reads, [Target("flakyshop")]);

        Assert.Single(source.Reads);
        Assert.Equal(SourceRefresh.WaitingForRetry, Assert.Single(worker.Sources).Decision);
    }

    [Fact]
    public async Task AReadingStoredByOnePathCountsAgainstTheOtherPathsDayCeiling()
    {
        var store = new Memory();
        var source = new Stub();
        var reads = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        var routePass = PassOver(store, source, perDay: 1);
        var workerPass = PassOver(store, source, perDay: 1);

        var route = await RunLikeTheProduct(routePass, reads, [Target("shopa")]);
        Assert.Equal(1, route.Refreshed);

        var worker = await RunLikeTheProduct(workerPass, reads, [Target("shopb")]);

        Assert.Equal(SourceRefresh.OverBudget, Assert.Single(worker.Sources).Decision);
        Assert.Equal(0, worker.Refreshed);
        // The one read the route made is the one the day's ceiling is counted from.
        Assert.Equal(1, await reads.ReadsSinceAsync(new DateTimeOffset(Now.UtcDateTime.Date, TimeSpan.Zero), TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The pass reports what it spent and what the cache answered, and the numbers are ones a fabricated value would miss.
    /// The clock moves five seconds per timestamp, so two reads must add up to ten seconds and the source the cache answered
    /// must add nothing; two refreshes against one hit must read 2.0, not the 1.0 a hardcoded ratio would give.
    /// </summary>
    [Fact]
    public async Task APassReportsItsTimingsAndItsHitsAgainstItsRefreshes()
    {
        var store = new Memory();
        var source = new Stub();
        var clock = new Ticking();
        var reads = new ReadingCache(store, FreshnessPolicy.Default, clock);
        var pass = PassOver(store, source, clock: clock);

        await RunLikeTheProduct(pass, reads, [Target("shopa")]);

        var second = await RunLikeTheProduct(pass, reads, [Target("shopa"), Target("shopb"), Target("shopc")]);

        Assert.Equal(2, second.Refreshed);
        Assert.Equal(1, second.Hits);
        Assert.Equal(2.0, second.RefreshToHitRatio);

        // Two reads at five seconds each; the hit contributes exactly nothing.
        Assert.Equal(TimeSpan.FromSeconds(10), second.Elapsed);
        Assert.Equal(TimeSpan.FromSeconds(5), second.Sources.Single(item => item.Source == "shopb").Duration);
        Assert.Equal(TimeSpan.FromSeconds(5), second.Sources.Single(item => item.Source == "shopc").Duration);
        Assert.Equal(TimeSpan.Zero, second.Sources.Single(item => item.Source == "shopa").Duration);
    }

    /// <summary>
    /// The plan's own acceptance asks that a warm cache costs no network. A second pass over a source that was just read
    /// must not call the reader at all - not call it and throw the result away - and must report the source as a hit with
    /// nothing spent on it.
    /// </summary>
    [Fact]
    public async Task APassOverAWarmCacheNeverCallsTheReader()
    {
        var store = new Memory();
        var source = new Stub();
        var clock = new Ticking();
        var reads = new ReadingCache(store, FreshnessPolicy.Default, clock);
        var pass = PassOver(store, source, clock: clock);

        await RunLikeTheProduct(pass, reads, [Target("shopa")]);
        Assert.Single(source.Reads);

        var second = await RunLikeTheProduct(pass, reads, [Target("shopa")]);

        Assert.Single(source.Reads);
        Assert.Equal(0, second.Refreshed);
        Assert.Equal(1, second.Hits);
        Assert.Equal(TimeSpan.Zero, second.Elapsed);
    }

    /// <summary>
    /// A reading older than the fresh window is not a reason to skip a source: the pass reads it again. Without this the
    /// pass could be "not reading anything" and the warm-cache test above would still pass.
    /// </summary>
    [Fact]
    public async Task AReadingOlderThanTheFreshWindowIsReadAgain()
    {
        var store = new Memory();
        var source = new Stub();
        var clock = new Ticking();
        var cache = new ReadingCache(store, FreshnessPolicy.Default, clock);
        var pass = PassOver(store, source, clock: clock);

        await cache.WriteAsync(
            "shopa",
            RefreshIdentity.Directory.Account,
            RefreshIdentity.Directory.Scope,
            RefreshIdentity.Directory.Version,
            RefreshIdentity.Directory.Window,
            RefreshIdentity.Directory.Config,
            "قراءة قديمة",
            Now.AddDays(-2),
            CacheKind.Observations,
            cancellationToken: TestContext.Current.CancellationToken);

        var report = await RunLikeTheProduct(pass, cache, [Target("shopa")]);

        Assert.Single(source.Reads);
        Assert.Equal(1, report.Refreshed);
        Assert.Equal(0, report.Hits);
    }

    /// <summary>
    /// The plan's acceptance asks for two passes over the same source at once. Both plan the read - neither can see the
    /// other's result yet - and the source is still read once, because the second pass waits on the first through the
    /// single flight. A pass that read it twice would spend twice on the same pull.
    /// </summary>
    [Fact]
    public async Task TwoPassesAtOnceOverOneSourceReadItOnce()
    {
        var store = new Memory();
        var source = new Stub { Delay = TimeSpan.FromMilliseconds(50) };
        var flight = new SingleFlight();
        var clock = new Ticking();
        var routePass = PassOver(store, source, clock: clock, flight: flight);
        var workerPass = PassOver(store, source, clock: clock, flight: flight);
        var reads = new ReadingCache(store, FreshnessPolicy.Default, clock);

        var reports = await Task.WhenAll(
            RunLikeTheProduct(routePass, reads, [Target("shopa")]),
            RunLikeTheProduct(workerPass, reads, [Target("shopa")]));

        Assert.Single(source.Reads);
        // Both planned a read: the one read is single-flight, not one pass finding the other's reading already stored.
        Assert.All(reports, report => Assert.Equal(SourceRefresh.Refresh, Assert.Single(report.Sources).Decision));
        Assert.All(reports, report => Assert.Equal(1, report.Refreshed));
    }

    /// <summary>
    /// The caller that joined an in-flight read stores nothing: the one that performed the read persists it. Without that,
    /// two passes write the same key twice and a store that is not an upsert can lose the reading on the second write.
    /// </summary>
    [Fact]
    public async Task AJoinedReadIsStoredOnceByTheCallerThatPerformedIt()
    {
        var store = new Memory();
        var source = new Stub { Delay = TimeSpan.FromMilliseconds(50) };
        var flight = new SingleFlight();
        var clock = new Ticking();
        var reads = new ReadingCache(store, FreshnessPolicy.Default, clock);

        var reports = await Task.WhenAll(
            RunLikeTheProduct(PassOver(store, source, clock: clock, flight: flight), reads, [Target("shopa")]),
            RunLikeTheProduct(PassOver(store, source, clock: clock, flight: flight), reads, [Target("shopa")]));

        Assert.Single(source.Reads);
        // One observation row, written once by one caller, and no failure row: the store is written once, not twice.
        Assert.Equal(1, store.Writes);
        Assert.Single(store.Entries.Values, entry => entry.Kind == CacheKind.Observations);
        Assert.DoesNotContain(store.Entries.Values, entry => entry.Kind == CacheKind.Failure);
        Assert.All(reports, report => Assert.Equal(1, report.Refreshed));
    }

    /// <summary>
    /// A read that failed is recorded once, by the caller that performed it. A caller that joined the failure reports it but
    /// must not count it again, or one broken read would look like two in a row and the backoff would jump.
    /// </summary>
    [Fact]
    public async Task ASharedFailureIsRecordedOnce()
    {
        var store = new Memory();
        var source = new Stub { Delay = TimeSpan.FromMilliseconds(50) };
        source.Fail("flakyshop");
        var flight = new SingleFlight();
        var clock = new Ticking();
        var reads = new ReadingCache(store, FreshnessPolicy.Default, clock);

        var reports = await Task.WhenAll(
            RunLikeTheProduct(PassOver(store, source, clock: clock, flight: flight), reads, [Target("flakyshop")]),
            RunLikeTheProduct(PassOver(store, source, clock: clock, flight: flight), reads, [Target("flakyshop")]));

        Assert.Single(source.Reads);
        Assert.All(reports, report => Assert.Equal(1, report.Failed));
        // One write for the one failure: a joiner that recorded it too would write twice.
        Assert.Equal(1, store.Writes);

        var failure = await reads.ReadFailureAsync(
            "flakyshop",
            RefreshIdentity.Directory.Account,
            RefreshIdentity.Directory.Scope,
            RefreshIdentity.Directory.Version,
            RefreshIdentity.Directory.Window,
            RefreshIdentity.Directory.Config,
            TestContext.Current.CancellationToken);

        Assert.NotNull(failure);
        Assert.Equal(1, failure.ConsecutiveFailures);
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
