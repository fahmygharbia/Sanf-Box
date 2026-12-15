namespace SanfBox.Application.Suppliers;

/// <summary>Where suppliers live. Writes are admin-only at the endpoint, not here.</summary>
public interface ISupplierStore
{
    Task<IReadOnlyList<SupplierRecord>> ListAsync(SupplierKind? kind, string? tag, string? query, CancellationToken cancellationToken);

    Task<SupplierRecord?> FindAsync(string id, CancellationToken cancellationToken);

    Task<SupplierRecord> CreateAsync(SupplierKind kind, string value, string title, IReadOnlyList<string> tags, string createdBy, CancellationToken cancellationToken);

    /// <summary>Title and tags only: the value is not editable, because a different channel is a different supplier.</summary>
    Task<SupplierRecord?> UpdateAsync(string id, string title, IReadOnlyList<string> tags, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken);
}
