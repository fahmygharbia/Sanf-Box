using SanfBox.Domain.Catalogue;
using SanfBox.Application.Jobs;
using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// One pass carried out: only what the plan decided is fetched, what comes back is stored so the next pass sees it, a
/// failure is reported rather than thrown, and one source is never fetched twice at once.
/// </summary>
public sealed class RefreshRunnerTests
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

    private static (RefreshRunner Runner, ReadingCache Cache, Memory Store) Build()
    {
        var store = new Memory();
        var cache = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        return (new RefreshRunner(cache, new SingleFlight(), new Clock()), cache, store);
    }

    private static Task<IReadOnlyList<RefreshResult>> Run(
        RefreshRunner runner,
        IReadOnlyList<RefreshWorkItem> plan,
        Func<RefreshCandidate, Task<string>> fetch) =>
        runner.RunAsync(plan, fetch, "account-1", "pack", "v1", "30d", "local", TestContext.Current.CancellationToken);

    private static RefreshWorkItem Item(string source, SourceRefresh decision) =>
        new(source, decision, null, null);

    [Fact]
    public async Task OnlyWhatThePlanDecidedIsFetched()
    {
        var (runner, _, _) = Build();
        var asked = new List<string>();

        var results = await Run(
            runner,
            [Item("due", SourceRefresh.Refresh), Item("fresh", SourceRefresh.NotDue), Item("off", SourceRefresh.Paused)],
            candidate =>
            {
                asked.Add(candidate.Source);
                return Task.FromResult("{\"p\":1}");
            });

        Assert.Equal(["due"], asked);
        Assert.True(results.Single(result => result.Source == "due").Fetched);
        Assert.False(results.Single(result => result.Source == "fresh").Fetched);
    }

    [Fact]
    public async Task WhatComesBackIsStoredForTheNextPass()
    {
        var (runner, cache, _) = Build();

        await Run(runner, [Item("shop", SourceRefresh.Refresh)], _ => Task.FromResult("{\"p\":1}"));
        var reading = await cache.ReadAsync("shop", "account-1", "pack", "v1", "30d", "local", CacheKind.Observations, TestContext.Current.CancellationToken);

        Assert.NotNull(reading);
        Assert.Equal("{\"p\":1}", reading!.Payload);
        Assert.Equal(FreshnessState.Fresh, reading.Freshness);
    }

    [Fact]
    public async Task AFailingSourceIsReportedAndTheOthersStillRun()
    {
        var (runner, _, _) = Build();

        var results = await Run(
            runner,
            [Item("broken", SourceRefresh.Refresh), Item("fine", SourceRefresh.Refresh)],
            candidate => candidate.Source == "broken"
                ? throw new InvalidOperationException("the source refused the read")
                : Task.FromResult("{\"p\":2}"));

        Assert.Equal("the source refused the read", results.Single(result => result.Source == "broken").Failure);
        Assert.True(results.Single(result => result.Source == "fine").Fetched);
    }

    [Fact]
    public async Task TwoOverlappingPassesFetchASourceOnce()
    {
        var (runner, _, _) = Build();
        var gate = new TaskCompletionSource();
        var calls = 0;

        Task<string> Fetch(RefreshCandidate candidate)
        {
            Interlocked.Increment(ref calls);
            return Slow();

            async Task<string> Slow()
            {
                await gate.Task;
                return "{\"p\":3}";
            }
        }

        var first = Run(runner, [Item("shop", SourceRefresh.Refresh)], Fetch);
        var second = Run(runner, [Item("shop", SourceRefresh.Refresh)], Fetch);

        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, calls);
    }
}
