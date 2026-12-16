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

    public DateTimeOffset CreatedAt { get; set; }
}
