using SanfBox.Domain.Catalogue;
using SanfBox.Application.Jobs;
using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The cache as the product uses it: one place that builds the key, applies the account scope and says how old the reading
/// is. These tests exist because a caller doing any of that itself would be a second definition of the same rules.
/// </summary>
public sealed class ReadingCacheTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }

    private sealed class Memory : IContentCache
    {
        public Dictionary<string, CachedEntry> Entries { get; } = new(StringComparer.Ordinal);

        public DateTimeOffset? LastCutoff { get; private set; }

        public Task<CachedEntry?> FindAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult(Entries.TryGetValue(id, out var entry) ? entry : null);

        public Task SaveAsync(CachedEntry entry, CancellationToken cancellationToken)
        {
            Entries[entry.Id] = entry;
            return Task.CompletedTask;
        }

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
        {
            LastCutoff = cutoff;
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

    private static (ReadingCache Cache, Memory Store, Clock Clock) Build()
    {
        var store = new Memory();
        var clock = new Clock(Now);
        return (new ReadingCache(store, FreshnessPolicy.Default, clock), store, clock);
    }

    [Fact]
    public async Task WhatIsWrittenIsFoundUnderTheSameKeyAndComesBackFresh()
    {
        var (cache, _, _) = Build();

        await cache.WriteAsync("shop", "account-1", "pack", "v1", "30d", "local", "{\"a\":1}", Now.AddHours(-1), CacheKind.Observations, cancellationToken: TestContext.Current.CancellationToken);
        var reading = await cache.ReadAsync("shop", "account-1", "pack", "v1", "30d", "local", CacheKind.Observations, TestContext.Current.CancellationToken);

        Assert.NotNull(reading);
        Assert.Equal("{\"a\":1}", reading!.Payload);
        Assert.Equal(FreshnessState.Fresh, reading.Freshness);
    }

    [Fact]
    public async Task AnotherAccountNeverReadsThisAccountsReading()
    {
        var (cache, _, _) = Build();

        await cache.WriteAsync("shop", "account-1", "pack", "v1", "30d", "local", "mine", Now, CacheKind.Observations, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Null(await cache.ReadAsync("shop", "account-2", "pack", "v1", "30d", "local", CacheKind.Observations, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task AnOldReadingComesBackStaleRatherThanCurrent()
    {
        var (cache, _, _) = Build();

        await cache.WriteAsync("shop", "account-1", "pack", "v1", "30d", "local", "old", Now.AddDays(-3), CacheKind.Observations, cancellationToken: TestContext.Current.CancellationToken);
        var reading = await cache.ReadAsync("shop", "account-1", "pack", "v1", "30d", "local", CacheKind.Observations, TestContext.Current.CancellationToken);

        Assert.Equal(FreshnessState.Stale, reading!.Freshness);
        Assert.Equal(Now.AddDays(-3), reading.ObservedAt);
    }

    [Fact]
    public async Task ACachedArtifactKeepsItsPathAndIsNotTheFacts()
    {
        var (cache, _, _) = Build();

        await cache.WriteAsync(
            "shop", "account-1", "pack", "v1", "30d", "local", string.Empty, Now,
            kind: CacheKind.Artifact, artifactPath: "/files/pack.docx", byteSize: 1024,
            cancellationToken: TestContext.Current.CancellationToken);

        var reading = await cache.ReadAsync("shop", "account-1", "pack", "v1", "30d", "local", CacheKind.Artifact, TestContext.Current.CancellationToken);

        Assert.Equal("/files/pack.docx", reading!.ArtifactPath);
    }

    [Fact]
    public async Task CleanupUsesTheRetentionAndRevocationIsPerAccount()
    {
        var (cache, store, _) = Build();

        await cache.WriteAsync("shop", "account-1", "pack", "v1", "30d", "local", "old", Now.AddDays(-30), CacheKind.Observations, cancellationToken: TestContext.Current.CancellationToken);
        await cache.WriteAsync("shop", "account-1", "pack", "v1", "30d", "local", "new", Now.AddDays(-1), CacheKind.Media, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(1, await cache.CleanupAsync(TimeSpan.FromDays(7), TestContext.Current.CancellationToken));
        Assert.Equal(Now.AddDays(-7), store.LastCutoff);

        Assert.Equal(1, await cache.RevokeAsync("account-1", TestContext.Current.CancellationToken));
        Assert.Empty(store.Entries);
    }
}
