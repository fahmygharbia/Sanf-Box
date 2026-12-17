using System.Text.Json;
using SanfBox.Application.Jobs;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Refresh;

/// <summary>
/// How a source has been failing: how many reads in a row, when the last one failed, and what it said. Zero failures is a
/// real answer - it means a read succeeded since the last failure - and null means nothing is known yet.
/// </summary>
public sealed record SourceFailure(int ConsecutiveFailures, DateTimeOffset LastFailureAt, string? Reason);

/// <summary>One cached reading as the caller needs it: the payload, when the source was read, and how much that reading can
/// still be trusted.</summary>
public sealed record CachedReading(string Payload, DateTimeOffset ObservedAt, FreshnessState Freshness, string? ArtifactPath);

/// <summary>
/// The cache as the rest of the product uses it. It exists so that the key, the freshness rule and the account scope are
/// applied in one place: a caller that built its own key, or read the entry without asking how old the reading is, would be
/// a second definition of the same rules - and the one thing that must not happen is an account reading somebody else's
/// entry or a stale price being presented as current.
///
/// Nothing here fetches. It answers "what do we already have, and may it be used" so the scheduler can decide what to read.
/// </summary>
public sealed class ReadingCache
{
    private readonly IContentCache _cache;
    private readonly FreshnessPolicy _freshness;
    private readonly TimeProvider _clock;

    /// <summary>The constructor is internal for the same reason the port is: the composition root builds it, callers use it.</summary>
    internal ReadingCache(IContentCache cache, FreshnessPolicy freshness, TimeProvider clock)
    {
        _cache = cache;
        _freshness = freshness;
        _clock = clock;
    }

    /// <summary>The reading for this exact identity, or null when there is none that can be used at all.</summary>
    public async Task<CachedReading?> ReadAsync(
        string source,
        string account,
        string scope,
        string version,
        string window,
        string config,
        CacheKind kind,
        CancellationToken cancellationToken)
    {
        var key = CacheKey.For(source, account, scope, version, window, config, kind);
        var entry = await _cache.FindAsync(key, cancellationToken).ConfigureAwait(false);

        if (entry is null)
        {
            return null;
        }

        return new CachedReading(
            entry.Payload,
            entry.ObservedAt,
            _freshness.Of(entry.ObservedAt, _clock.GetUtcNow()),
            entry.ArtifactPath);
    }

    /// <summary>Stores a reading under the same key <see cref="ReadAsync"/> would look for.</summary>
    public Task WriteAsync(
        string source,
        string account,
        string scope,
        string version,
        string window,
        string config,
        string payload,
        DateTimeOffset observedAt,
        CacheKind kind,
        string? artifactPath = null,
        int byteSize = 0,
        string? digest = null,
        CancellationToken cancellationToken = default) =>
        _cache.SaveAsync(
            new CachedEntry(
                CacheKey.For(source, account, scope, version, window, config, kind),
                kind,
                source,
                account,
                payload,
                observedAt,
                _clock.GetUtcNow(),
                artifactPath,
                byteSize,
                digest),
            cancellationToken);

    /// <summary>
    /// How this source has been failing, as the runner recorded it, or null when nothing is known. This is where the
    /// backoff's input comes from: the failure happens at the fetch, so the fetch's caller is the only place that knows it.
    /// </summary>
    public async Task<SourceFailure?> ReadFailureAsync(
        string source,
        string account,
        string scope,
        string version,
        string window,
        string config,
        CancellationToken cancellationToken)
    {
        var key = CacheKey.For(source, account, scope, version, window, config, CacheKind.Failure);
        var entry = await _cache.FindAsync(key, cancellationToken).ConfigureAwait(false);

        if (entry is null)
        {
            return null;
        }

        var record = JsonSerializer.Deserialize<FailureRecord>(entry.Payload);

        return record is null
            ? null
            : new SourceFailure(record.Failures, record.At, record.Reason);
    }

    /// <summary>Records one more failed read of this source and answers the state it left behind.</summary>
    public async Task<SourceFailure> RecordFailureAsync(
        string source,
        string account,
        string scope,
        string version,
        string window,
        string config,
        string reason,
        CancellationToken cancellationToken)
    {
        var known = await ReadFailureAsync(source, account, scope, version, window, config, cancellationToken)
            .ConfigureAwait(false);

        var next = new SourceFailure((known?.ConsecutiveFailures ?? 0) + 1, _clock.GetUtcNow(), reason);

        await WriteFailureAsync(source, account, scope, version, window, config, next, cancellationToken)
            .ConfigureAwait(false);

        return next;
    }

    /// <summary>
    /// Records that a read of this source succeeded. It only writes when a failure was recorded before, so a healthy source
    /// costs nothing, and it writes zero rather than deleting so "healthy since the last failure" stays distinguishable
    /// from "nothing known".
    /// </summary>
    public async Task ClearFailureAsync(
        string source,
        string account,
        string scope,
        string version,
        string window,
        string config,
        CancellationToken cancellationToken)
    {
        var known = await ReadFailureAsync(source, account, scope, version, window, config, cancellationToken)
            .ConfigureAwait(false);

        if (known is null || known.ConsecutiveFailures == 0)
        {
            return;
        }

        await WriteFailureAsync(
                source,
                account,
                scope,
                version,
                window,
                config,
                new SourceFailure(0, _clock.GetUtcNow(), null),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private Task WriteFailureAsync(
        string source,
        string account,
        string scope,
        string version,
        string window,
        string config,
        SourceFailure failure,
        CancellationToken cancellationToken) =>
        WriteAsync(
            source,
            account,
            scope,
            version,
            window,
            config,
            JsonSerializer.Serialize(new FailureRecord(failure.ConsecutiveFailures, failure.LastFailureAt, failure.Reason)),
            failure.LastFailureAt,
            CacheKind.Failure,
            cancellationToken: cancellationToken);

    private sealed record FailureRecord(int Failures, DateTimeOffset At, string? Reason);

    /// <summary>How many readings were observed since the given instant: the day's refresh count.</summary>
    public Task<int> ReadsSinceAsync(DateTimeOffset since, CancellationToken cancellationToken) =>
        _cache.CountObservedSinceAsync(since, cancellationToken);

    /// <summary>Removes readings observed before the retention cutoff, and answers how many went.</summary>
    public Task<int> CleanupAsync(TimeSpan retention, CancellationToken cancellationToken) =>
        _cache.DeleteOlderThanAsync(_clock.GetUtcNow() - retention, cancellationToken);

    /// <summary>Removes one account's readings and media, for a revoked account.</summary>
    public Task<int> RevokeAsync(string account, CancellationToken cancellationToken) =>
        _cache.DeleteForAccountAsync(account, cancellationToken);
}
