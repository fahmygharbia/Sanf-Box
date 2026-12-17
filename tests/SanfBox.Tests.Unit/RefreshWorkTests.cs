using SanfBox.Domain.Catalogue;
using SanfBox.Application.Jobs;
using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// One pass, decided. The rules are already tested one at a time; this is the order they are applied in, and that the cache
/// is read for every source rather than only the ones being fetched.
/// </summary>
public sealed class RefreshWorkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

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

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);

        public Task<int> DeleteForAccountAsync(string account, CancellationToken cancellationToken) => Task.FromResult(0);
        public Task<int> CountObservedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
            Task.FromResult(Entries.Values.Count(entry => entry.ObservedAt >= since && entry.Kind == CacheKind.Observations));

    }

    private static (RefreshWork Work, Memory Store) Build(int perRun = 20)
    {
        var store = new Memory();
        var cache = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        var rules = new SourceRefreshRules(new RefreshPolicy(TimeSpan.FromHours(12), perRun, 100), FailureBackoff.Default);
        return (new RefreshWork(cache, rules, new Clock()), store);
    }

    private static Task<IReadOnlyList<RefreshWorkItem>> Plan(
        RefreshWork work,
        IEnumerable<RefreshCandidate> candidates,
        Func<string, (int, DateTimeOffset?)>? state = null,
        int refreshesToday = 0) =>
        work.PlanAsync(
            candidates,
            state ?? (_ => (0, null)),
            "account-1",
            refreshesToday,
            "pack",
            "v1",
            "30d",
            "local",
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task ASourceNeverReadIsFetchedAndOneReadAnHourAgoIsNot()
    {
        var (work, _) = Build();

        var items = await Plan(work, [new RefreshCandidate("never", null), new RefreshCandidate("fresh", Now.AddHours(-1))]);

        Assert.True(items.Single(item => item.Source == "never").ShouldFetch);
        Assert.Equal(SourceRefresh.NotDue, items.Single(item => item.Source == "fresh").Decision);
    }

    [Fact]
    public async Task TheCachedReadingIsReportedForEverySourceEvenWhenItIsNotFetched()
    {
        var (work, store) = Build();
        var cache = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        await cache.WriteAsync("recent", "account-1", "pack", "v1", "30d", "local", "{\"p\":1}", Now.AddHours(-2), CacheKind.Observations, cancellationToken: TestContext.Current.CancellationToken);

        var items = await Plan(work, [new RefreshCandidate("recent", Now.AddHours(-2))]);

        var item = Assert.Single(items);
        Assert.Equal(SourceRefresh.NotDue, item.Decision);
        Assert.NotNull(item.Cached);
        Assert.Equal(FreshnessState.Fresh, item.Cached!.Freshness);
    }

    [Fact]
    public async Task ASourceInsideItsBackoffWaitsAndSaysWhenItMayBeTried()
    {
        var (work, _) = Build();

        var items = await Plan(
            work,
            [new RefreshCandidate("flaky", null)],
            state: _ => (2, Now.AddMinutes(-9)));

        var item = Assert.Single(items);
        Assert.Equal(SourceRefresh.WaitingForRetry, item.Decision);
        Assert.Equal(Now.AddMinutes(1), item.RetryAt);
        Assert.False(item.ShouldFetch);
    }

    [Fact]
    public async Task APausedSourceIsReportedPausedAndNeverFetched()
    {
        var (work, _) = Build();

        var items = await Plan(work, [new RefreshCandidate("off", null, Paused: true)]);

        Assert.Equal(SourceRefresh.Paused, Assert.Single(items).Decision);
    }

    /// <summary>
    /// The cache is what knows when a source was last read: a caller that says nothing about the age does not make the
    /// source look never read, which is the bug this rule was written for.
    /// </summary>
    [Fact]
    public async Task ACachedReadingIsWhatMakesASourceNotDueWhenTheCallerSaysNothing()
    {
        var (work, store) = Build();
        var cache = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        await cache.WriteAsync("shop", "account-1", "pack", "v1", "30d", "local", "{\"p\":1}", Now.AddHours(-1), CacheKind.Observations, cancellationToken: TestContext.Current.CancellationToken);

        var items = await Plan(work, [new RefreshCandidate("shop", null)]);

        Assert.Equal(SourceRefresh.NotDue, Assert.Single(items).Decision);
    }

    /// <summary>
    /// A caller that does know when the source was last read outranks the cache: the directory may have been read more
    /// recently than anything cached here.
    /// </summary>
    [Fact]
    public async Task AClaimedLastReadOutranksTheCachedReading()
    {
        var (work, store) = Build();
        var cache = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        await cache.WriteAsync("shop", "account-1", "pack", "v1", "30d", "local", "{\"p\":1}", Now.AddMinutes(-5), CacheKind.Observations, cancellationToken: TestContext.Current.CancellationToken);

        var items = await Plan(work, [new RefreshCandidate("shop", Now.AddDays(-3))]);

        Assert.True(Assert.Single(items).ShouldFetch);
    }

    /// <summary>
    /// The tight ceiling has to go to the source whose age cannot be established, not to one that merely looks older when
    /// sorted on the raw value. This is the same rule the planner uses, and it is one function for that reason.
    /// </summary>
    [Fact]
    public async Task AFutureDatedSourceTakesTheCeilingSlotAheadOfAnOrdinaryDueOne()
    {
        var (work, _) = Build(perRun: 1);

        var items = await Plan(
            work,
            [new RefreshCandidate("ordinary", Now.AddDays(-9)), new RefreshCandidate("future", Now.AddHours(2))]);

        Assert.True(items.Single(item => item.Source == "future").ShouldFetch);
        Assert.Equal(SourceRefresh.OverBudget, items.Single(item => item.Source == "ordinary").Decision);
    }

    [Fact]
    public async Task TheRunsCeilingStopsFetchingRatherThanDroppingTheSources()
    {
        var (work, _) = Build(perRun: 1);

        var items = await Plan(work, [new RefreshCandidate("one", null), new RefreshCandidate("two", null)]);

        Assert.Equal(2, items.Count);
        Assert.Single(items, item => item.ShouldFetch);
        Assert.Single(items, item => item.Decision == SourceRefresh.OverBudget);
    }
}
