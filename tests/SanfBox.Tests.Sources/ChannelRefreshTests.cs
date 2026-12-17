using SanfBox.Application.Jobs;
using SanfBox.Application.Ports;
using SanfBox.Application.Refresh;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The whole path for one channel: the plan decides, the reader reads, the cache keeps it. These tests are about the order
/// and the write-back, not about the individual rules, which have their own files.
/// </summary>
public sealed class ChannelRefreshTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

    private static ChannelHandle Handle() =>
        ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException();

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

    private sealed class Stub(int posts) : IChannelSource
    {
        public int Reads { get; private set; }

        public string Name => "stub";

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(handle, "متجر", "", [], null, null)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            ChannelReadState state,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            Reads++;
            state.Notice = SourceNotice.Complete(pages: 1, products: posts, pageCap: 20);
            for (var index = 0; index < posts; index++)
            {
                yield return new ChannelPost(handle, index + 1, Now.AddDays(-1), "شامبو " + index, []);
                await Task.Yield();
            }
        }
    }

    private static (ChannelRefresh Refresh, Memory Store, Stub Source) Build(int posts = 2)
    {
        var store = new Memory();
        var source = new Stub(posts);
        var cache = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        var rules = new SourceRefreshRules(new RefreshPolicy(TimeSpan.FromHours(12), 20, 100), FailureBackoff.Default);
        var work = new RefreshWork(cache, rules, new Clock());
        var runner = new RefreshRunner(cache, new SingleFlight(), new Clock());
        var reading = new ChannelReading(source);

        return (new ChannelRefresh(work, runner, reading), store, source);
    }

    private static Task<IReadOnlyList<(RefreshWorkItem Plan, RefreshResult Result)>> Run(ChannelRefresh refresh, int refreshesToday = 0) =>
        refresh.RunAsync(
            Handle(),
            ChannelPostWindow.LastYear(Now),
            _ => (0, null),
            "account-1",
            refreshesToday,
            "pack",
            "v1",
            "30d",
            "local",
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task AChannelIsReadOnceAndWhatCameBackIsStored()
    {
        var (refresh, store, source) = Build();

        var results = await Run(refresh);

        Assert.Equal(1, source.Reads);
        Assert.True(Assert.Single(results).Result.Fetched);
        Assert.Single(store.Entries);
        Assert.Contains("\"posts\":", store.Entries.Values.Single().Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AChannelAlreadyReadInsideItsAgeIsNotReadAgain()
    {
        var (refresh, _, source) = Build();

        await Run(refresh);
        var second = await Run(refresh);

        // The first pass stored a reading observed now, so the second pass finds it too fresh to read again.
        Assert.Equal(1, source.Reads);
        Assert.False(Assert.Single(second).Result.Fetched);
        Assert.Equal(SourceRefresh.NotDue, Assert.Single(second).Plan.Decision);
    }

    [Fact]
    public async Task ACeilingOfZeroRefreshesTodayStopsTheRead()
    {
        var (refresh, store, source) = Build();

        var results = await Run(refresh, refreshesToday: 100);

        Assert.Equal(0, source.Reads);
        Assert.Empty(store.Entries);
        Assert.False(Assert.Single(results).Result.Fetched);
        Assert.Equal(SourceRefresh.OverBudget, Assert.Single(results).Plan.Decision);
    }
}
