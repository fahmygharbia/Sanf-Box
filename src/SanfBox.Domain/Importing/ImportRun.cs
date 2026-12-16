namespace SanfBox.Domain.Importing;

/// <summary>Where an import got to. A preview is a file read and checked; a commit is rows written into the catalogue.</summary>
public enum ImportRunState
{
    Previewed,
    Committed,
}

/// <summary>
/// One file as it was imported: whose it is, which supplier it came from, what it was, where its bytes are kept, what
/// the digest of those bytes is, and what came of reading it. The digest is what makes a repeated upload the same
/// import rather than a second one, and the stored path is where the file itself lives so a commit re-reads the bytes
/// the person actually sent instead of asking for them again.
/// </summary>
public sealed record ImportRun(
    string Id,
    string AccountId,
    string? SupplierId,
    ImportSource Source,
    string FileName,
    string Digest,
    long ByteSize,
    string StoredPath,
    int RowCount,
    int FaultCount,
    int CommittedCount,
    ImportRunState State,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CommittedAt)
{
    /// <summary>The run is readable only by the account that owns it. A run id is not a permission.</summary>
    public bool IsOwnedBy(string accountId) => string.Equals(AccountId, accountId, StringComparison.Ordinal);
}
