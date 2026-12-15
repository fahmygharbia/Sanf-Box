using SanfBox.Application.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>One supplier: a Telegram channel or a website, with the title and tags an admin gave it.</summary>
public sealed class Supplier
{
    public required string Id { get; set; }

    public SupplierKind Kind { get; set; }

    /// <summary>The normalised handle or the normalised URL. Unique per kind.</summary>
    public required string Value { get; set; }

    public required string Title { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public required string CreatedBy { get; set; }

    public List<SupplierTag> Tags { get; set; } = [];
}

/// <summary>One tag of one supplier. Its own table, so "every supplier tagged أطفال" is a query.</summary>
public sealed class SupplierTag
{
    public required string SupplierId { get; set; }

    public required string Tag { get; set; }
}
