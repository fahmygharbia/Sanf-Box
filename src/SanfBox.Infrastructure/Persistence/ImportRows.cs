using SanfBox.Domain.Importing;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One imported file as stored. The digest is unique per account, which is what makes a repeated upload the same
/// import instead of a second one, and the stored path is a name this tool made up rather than the name the uploader
/// gave, so nothing a person types becomes part of a path.
/// </summary>
public sealed class ImportRunRow
{
    public required string Id { get; set; }

    public required string AccountId { get; set; }

    public string? SupplierId { get; set; }

    /// <summary>The supplier as the identity uses it: the id, or empty when the file was sent without one. A non-null
    /// column so the unique key means the same thing on both engines, where a NULL would not.</summary>
    public required string SupplierScope { get; set; }

    public ImportSource Source { get; set; }

    public required string FileName { get; set; }

    public required string Digest { get; set; }

    public long ByteSize { get; set; }

    public required string StoredPath { get; set; }

    public int RowCount { get; set; }

    public int FaultCount { get; set; }

    public int CommittedCount { get; set; }

    public ImportRunState State { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? CommittedAt { get; set; }
}
