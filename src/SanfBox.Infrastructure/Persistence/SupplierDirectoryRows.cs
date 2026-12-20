using SanfBox.Domain.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// What a supplier is beyond its title: whether it may appear in the directory, and how it is filed. One row per
/// supplier, added beside the existing supplier row rather than reshaping it, so the table that already holds
/// his suppliers keeps working while the directory grows around it.
/// </summary>
public sealed class SupplierProfile
{
    public required string SupplierId { get; set; }

    public SupplierVisibility Visibility { get; set; } = SupplierVisibility.Hidden;

    public string? Category { get; set; }

    public string? Geography { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }
}

/// <summary>
/// One source of one supplier: a channel, a website, a file the supplier sent, or a record an operator typed.
/// The identity key is what stops the same shop being listed twice under two ways of writing it.
/// </summary>
public sealed class SupplierSourceRow
{
    public required string Id { get; set; }

    public required string SupplierId { get; set; }

    public SourceKind Kind { get; set; }

    /// <summary>The value as it was given, so the person can see what they typed.</summary>
    public required string Value { get; set; }

    /// <summary>The normalised identity. Unique across all sources: one source is one row.</summary>
    public required string IdentityKey { get; set; }

    public SourceStatus Status { get; set; } = SourceStatus.Proposed;

    /// <summary>The account that proposed it, which is the only account that may read it until it is qualified.</summary>
    public string? ProposedBy { get; set; }

    public DateTimeOffset? QualifiedAt { get; set; }

    /// <summary>
    /// When the authorization ends, or null for a source with no end date. Expiry is read from this value against the
    /// clock rather than written into <see cref="Status"/>, so nothing has to run to make a source expire.
    /// </summary>
    public DateTimeOffset? ExpiresAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>
/// One change to a supplier or one of its sources, with who did it, why, and when. Append-only: nothing here is
/// ever updated, because a trail that can be rewritten is not a trail. Hiding and unhiding are the changes the
/// plan calls out by name, and the same row covers qualifying, denying, pausing and adding a source.
/// </summary>
public sealed class SupplierAuditRow
{
    public required string Id { get; set; }

    public required string SupplierId { get; set; }

    /// <summary>
    /// What changed: source-added, source-qualified, source-denied, source-paused, source-expired, source-revoked,
    /// source-reauthorised, supplier-hidden, supplier-shown.
    /// </summary>
    public required string Action { get; set; }

    /// <summary>The source this change was about, when it was about one.</summary>
    public string? SourceIdentityKey { get; set; }

    public required string Actor { get; set; }

    public string? Reason { get; set; }

    public DateTimeOffset At { get; set; }
}

/// <summary>
/// One contact a supplier's page published, with the reading that produced it. A contact exists only because a reading
/// found it, so the date and the address it was read from are part of the row: a contact nobody can trace is a contact
/// nobody should message. One supplier's contacts are replaced by each new reading, because a page that stopped printing a
/// number has stopped publishing it.
/// </summary>
public sealed class SupplierContactRow
{
    public required string Id { get; set; }

    public required string SupplierId { get; set; }

    public SanfBox.Domain.Channels.ContactKind Kind { get; set; }

    /// <summary>The value as the page printed it, so the person sees the same line the supplier wrote.</summary>
    public required string Value { get; set; }

    public DateTimeOffset ReadAt { get; set; }

    /// <summary>Where the reading happened: the channel or the shop the contact was printed on.</summary>
    public string? SourceReference { get; set; }

    /// <summary>
    /// Who recorded this contact by hand, or null when it came from a page reading. One table holds both because they are the same fact -
    /// a way to reach this supplier - and this column is the only thing that tells them apart: a reading is replaced by the next reading,
    /// and a typed contact survives it.
    /// </summary>
    public string? RecordedBy { get; set; }

    /// <summary>When somebody recorded it by hand, or null for a reading.</summary>
    public DateTimeOffset? RecordedAt { get; set; }
}
