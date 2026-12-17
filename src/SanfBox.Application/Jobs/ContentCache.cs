namespace SanfBox.Application.Jobs;

/// <summary>
/// What a cached entry is: the structured reading of a source, the media it pointed at, or a built artifact. They are kept
/// apart rather than in one bucket because they age differently and are deleted for different reasons - a revoked account
/// loses its readings and its media, but an issued pack is a record.
/// </summary>
public enum CacheKind
{
    /// <summary>The structured facts read from a source: names, prices, codes.</summary>
    Observations,

    /// <summary>Pictures and files the reading refers to, kept beside it.</summary>
    Media,

    /// <summary>A generated file: a pack, an export.</summary>
    Artifact,

    /// <summary>
    /// The posts a source used to list and a later complete reading no longer does. Kept as a reading of its own kind so the
    /// evidence of a withdrawal sits beside the readings it was drawn from, and expires with them.
    /// </summary>
    Withdrawn,

    /// <summary>
    /// The record of a read that failed: how many times in a row, when it last happened, and why. It is a cache entry
    /// rather than a column because it is keyed by exactly the identity of the reading it stands in for, and because a
    /// failure older than the retention window no longer decides anything - the longest backoff is an hour.
    /// </summary>
    Failure,
}

/// <summary>
/// One cached entry. <see cref="ObservedAt"/> is when the source was read, not when the row was written, because freshness
/// is a question about the source: a row copied from an old reading is still old.
/// </summary>
public sealed record CachedEntry(
    string Id,
    CacheKind Kind,
    string Source,
    string Account,
    string Payload,
    DateTimeOffset ObservedAt,
    DateTimeOffset StoredAt,
    string? ArtifactPath = null,
    int ByteSize = 0,
    string? Digest = null);

/// <summary>
/// The structured cache, internal on purpose: `ReadingCache` is the public way in, so a caller cannot take an id and read
/// an entry without the freshness and account rules being applied. Three properties matter: an entry is only ever found under the full key it was stored with (so
/// one account cannot be served another's reading), a revoked account's entries can be removed without touching anyone
/// else's, and entries older than a cutoff can be cleaned up so the table does not grow for ever.
/// </summary>
internal interface IContentCache
{
    Task<CachedEntry?> FindAsync(string id, CancellationToken cancellationToken);

    Task SaveAsync(CachedEntry entry, CancellationToken cancellationToken);

    /// <summary>Removes entries whose reading is older than the cutoff, and answers how many went.</summary>
    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    /// <summary>Removes one account's entries, for a revoked account. Answers how many went.</summary>
    Task<int> DeleteForAccountAsync(string account, CancellationToken cancellationToken);

    /// <summary>
    /// How many observation readings were taken at or after this instant. That is what a day's refresh ceiling is counted from: the
    /// cache is the record of what was actually read, so counting it is counting the reads rather than a second tally that
    /// could disagree with them.
    /// </summary>
    Task<int> CountObservedSinceAsync(DateTimeOffset since, CancellationToken cancellationToken);
}
