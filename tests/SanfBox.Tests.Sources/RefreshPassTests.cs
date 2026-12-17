using SanfBox.Application.Jobs;
using SanfBox.Application.Ports;
using SanfBox.Application.Refresh;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The one pass behind both the admin route and the background worker. The two things that matter: off means no read at all,
/// and every source comes back with the reason it was skipped, because a quiet pass and a broken one look identical
/// otherwise.
/// </summary>
public sealed class RefreshPassTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 2, 0, 0, TimeSpan.Zero);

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
    }

    private sealed class Stub : IChannelSource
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
            state.Notice = SourceNotice.Complete(pages: 1, products: 1, pageCap: 20);
            yield return new ChannelPost(handle, 1, Now.AddDays(-1), "شامبو", []);
            await Task.Yield();
        }
    }

    private static (RefreshPass Pass, Stub Source, Memory Store) Build(bool enabled)
    {
        var store = new Memory();
        var source = new Stub();
        var cache = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        var rules = new SourceRefreshRules(new RefreshPolicy(TimeSpan.FromHours(12), 20, 100), FailureBackoff.Default);
        var work = new RefreshWork(cache, rules, new Clock());
        var runner = new RefreshRunner(cache, new SingleFlight(), new Clock());
        var channel = new ChannelRefresh(work, runner, new ChannelReading(source));
        var options = new RefreshOptions { Enabled = enabled };

        return (new RefreshPass(channel, options, new Clock()), source, store);
    }

    private static Task<RefreshReport> Run(RefreshPass pass, int refreshesToday = 0) =>
        pass.RunAsync(
            [new RefreshTarget(Handle(), ChannelPostWindow.LastYear(Now))],
            _ => (0, null),
            "account-1",
            refreshesToday,
            "pack",
            "v1",
            "30d",
            "local",
            TestContext.Current.CancellationToken);

    [Fact]
    public async Task WithTheSwitchOffNothingIsReadAtAll()
    {
        var (pass, source, store) = Build(enabled: false);

        var report = await Run(pass);

        // Not "no exception": the reader is never called, and nothing is written.
        Assert.Equal(0, source.Reads);
        Assert.Empty(store.Entries);
        Assert.False(report.Enabled);
        var sourceReport = Assert.Single(report.Sources);
        Assert.Equal(SourceRefresh.Disabled, sourceReport.Decision);
        Assert.False(string.IsNullOrWhiteSpace(sourceReport.Reason));
    }

    [Fact]
    public async Task WithTheSwitchOnADueSourceIsReadAndReportedAsRefreshed()
    {
        var (pass, source, _) = Build(enabled: true);

        var report = await Run(pass);

        Assert.Equal(1, source.Reads);
        Assert.True(report.Enabled);
        Assert.True(Assert.Single(report.Sources).Refreshed);
        Assert.Null(Assert.Single(report.Sources).Reason);
    }

    [Fact]
    public async Task ASourceThatIsNotDueIsReportedWithItsReasonRatherThanSilently()
    {
        var (pass, _, _) = Build(enabled: true);

        await Run(pass);
        var second = await Run(pass);

        var sourceReport = Assert.Single(second.Sources);
        Assert.False(sourceReport.Refreshed);
        Assert.Equal(SourceRefresh.NotDue, sourceReport.Decision);
        Assert.False(string.IsNullOrWhiteSpace(sourceReport.Reason));
    }

    [Fact]
    public async Task ASpentCeilingIsReportedAsOverBudgetNotAsNothingToDo()
    {
        var (pass, source, _) = Build(enabled: true);

        var report = await Run(pass, refreshesToday: 500);

        Assert.Equal(0, source.Reads);
        Assert.Equal(SourceRefresh.OverBudget, Assert.Single(report.Sources).Decision);
        Assert.False(string.IsNullOrWhiteSpace(Assert.Single(report.Sources).Reason));
    }
}
