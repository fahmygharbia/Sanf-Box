namespace SanfBox.Application.Suppliers;

/// <summary>One supplier, with its title and tags. A supplier exists only because an admin added it.</summary>
public sealed record SupplierRecord(
    string Id,
    SupplierKind Kind,
    string Value,
    string Title,
    IReadOnlyList<string> Tags,
    DateTimeOffset CreatedAt,
    string CreatedBy);
