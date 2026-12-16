using SanfBox.Domain.Importing;

namespace SanfBox.Application.Importing;

/// <summary>
/// The record of imports. Every method takes the account asking, and a run is only ever reached through it: one
/// account cannot read another account's file, its rows or its stored bytes by knowing an id.
/// </summary>
public interface IImportStore
{
    /// <summary>
    /// The run of this account and this supplier that already holds these exact bytes, if there is one. The supplier is
    /// part of the identity: the same file sent for two suppliers is two imports, and a lookup that ignored the supplier
    /// would answer with the wrong one and commit to it.
    /// </summary>
    Task<ImportRun?> FindByDigestAsync(string accountId, string digest, string? supplierId, CancellationToken cancellationToken);

    Task<ImportRun?> FindAsync(string accountId, string importId, CancellationToken cancellationToken);

    Task<IReadOnlyList<ImportRun>> ListAsync(string accountId, CancellationToken cancellationToken);

    Task AddAsync(ImportRun run, CancellationToken cancellationToken);

    /// <summary>Records that a preview became rows. The row count written is kept with the run that wrote it.</summary>
    Task MarkCommittedAsync(string accountId, string importId, int committedCount, DateTimeOffset committedAt, CancellationToken cancellationToken);
}

/// <summary>
/// Where an uploaded file's bytes are kept between the preview and the commit. The name it is stored under is derived
/// from the account and the digest, never from the name the uploader gave: a file name is outside input, and a path
/// built from one is how a write lands somewhere it was never meant to.
/// </summary>
public interface IImportFileStore
{
    Task<string> SaveAsync(string accountId, string digest, ReadOnlySpan<byte> content, CancellationToken cancellationToken);

    Task<Stream> OpenAsync(string accountId, string storedPath, CancellationToken cancellationToken);
}
