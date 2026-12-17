using SanfBox.Application.Jobs;
using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A post that disappeared from a source, established only by comparing two complete readings. The plan is explicit that a
/// partial crawl cannot establish deletion, so most of these tests are about the cases where the answer must be "nothing".
/// </summary>
public sealed class WithdrawnPostsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

    /// <summary>The shape ChannelReading actually writes: camelCase, numeric post ids, coverage from the read's own notice.</summary>
    private static string Payload(string coverage, bool claimsFullHistory, params long[] ids) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            channel = "samplechannel",
            source = "Telegram",
            coverage,
            stoppedBecause = claimsFullHistory ? "RanOut" : "Ceiling",
            claimsFullHistory,
            posts = ids.Select(id => new { id, publishedAt = Now, text = "post", media = Array.Empty<object>() }),
        });

    [Fact]
    public void APostInTheOldReadingAndNotTheNewOneIsWithdrawn()
    {
        var previous = WithdrawnPosts.FactsOf(Payload("Complete", true, 1, 2, 3));
        var fresh = WithdrawnPosts.FactsOf(Payload("Complete", true, 1, 3));

        Assert.Equal(["2"], WithdrawnPosts.Between(previous, fresh));
    }

    [Fact]
    public void ACappedReadWithdrawsNothing()
    {
        // A source we stopped reading early says nothing about what was taken down.
        var previous = WithdrawnPosts.FactsOf(Payload("Complete", true, 1, 2));
        var capped = WithdrawnPosts.FactsOf(Payload("Capped", false, 1));

        Assert.Empty(WithdrawnPosts.Between(previous, capped));
        Assert.Empty(WithdrawnPosts.Between(capped, previous));
    }

    [Fact]
    public void APartialReadWithdrawsNothing()
    {
        var previous = WithdrawnPosts.FactsOf(Payload("Complete", true, 1, 2));
        var partial = WithdrawnPosts.FactsOf(Payload("Partial", false, 1));

        Assert.Empty(WithdrawnPosts.Between(previous, partial));
    }

    [Fact]
    public void AMissingPreviousReadingWithdrawsNothing()
    {
        Assert.Empty(WithdrawnPosts.Between(null, WithdrawnPosts.FactsOf(Payload("Complete", true, 1))));
        Assert.Empty(WithdrawnPosts.Between(WithdrawnPosts.FactsOf(Payload("Complete", true, 1)), null));
    }

    [Fact]
    public void PayloadThatIsNotAReadingIsIgnored()
    {
        Assert.Null(WithdrawnPosts.FactsOf("not json"));
        Assert.Null(WithdrawnPosts.FactsOf(string.Empty));
    }

    [Fact]
    public async Task TheRunnerRecordsTheWithdrawnPostsItFound()
    {
        // The real runner, not the comparison alone: the first pass stores a reading with two posts, the second pass returns
        // one of them, and what the runner records has to be the missing post - as a reading of its own kind.
        var store = new Memory();
        var cache = new ReadingCache(store, FreshnessPolicy.Default, new Clock());
        var runner = new RefreshRunner(cache, new SingleFlight(), new Clock());
        var plan = new[] { new RefreshWorkItem("samplechannel", SourceRefresh.Refresh, null, null) };

        await runner.RunAsync(plan, _ => Task.FromResult(Payload("Complete", true, 1, 2)), "account-1", "pack", "v1", "30d", "local", TestContext.Current.CancellationToken);
        var second = await runner.RunAsync(plan, _ => Task.FromResult(Payload("Complete", true, 1)), "account-1", "pack", "v1", "30d", "local", TestContext.Current.CancellationToken);

        Assert.Equal(1, second[0].Withdrawn);
        var recorded = Assert.Single(store.Entries.Values, entry => entry.Kind == CacheKind.Withdrawn);
        Assert.Contains("2", recorded.Payload, StringComparison.Ordinal);
    }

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
}
