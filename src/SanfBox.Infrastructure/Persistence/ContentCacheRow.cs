namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One cached entry. The id is the cache key itself - the hash of source, account, scope, version, window and config - so
/// two accounts can never collide on one row, and a lookup cannot find an entry stored for somebody else.
/// </summary>
public sealed class ContentCacheRow
{
    public string Id { get; set; } = string.Empty;

    /// <summary>Observations, Media or Artifact.</summary>
    public string Kind { get; set; } = string.Empty;

    public string Source { get; set; } = string.Empty;

    public string Account { get; set; } = string.Empty;

    /// <summary>The structured reading, as JSON.</summary>
    public string Payload { get; set; } = string.Empty;

    /// <summary>Where a media file or artifact lives, when the entry is one. The bytes are not in this table.</summary>
    public string? ArtifactPath { get; set; }

    public int ByteSize { get; set; }

    /// <summary>The digest of what was stored, so a changed source is a different entry rather than a silent overwrite.</summary>
    public string? Digest { get; set; }

    /// <summary>When the source was read - the fact freshness is measured from.</summary>
    public DateTimeOffset ObservedAt { get; set; }

    public DateTimeOffset StoredAt { get; set; }
}
