using SanfBox.Domain.Packaging;

namespace SanfBox.Application.Packaging;

/// <summary>
/// Package drafts, scoped to the account that made them. A draft belonging to another account is not found rather than refused,
/// because the store never reaches it.
/// </summary>
public interface IPackageDraftStore
{
    Task<PackageDraft> CreateAsync(
        string accountId,
        string? supplierId,
        IReadOnlyList<string> formats,
        int? rowCap,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<PackageDraft>> ListAsync(string accountId, CancellationToken cancellationToken);

    Task<PackageDraft?> FindAsync(string accountId, string id, CancellationToken cancellationToken);

    /// <summary>
    /// Sets the price the operator approved for this package. Scoped to the account that made the draft, and answered false when the
    /// draft is not that account's.
    /// </summary>
    Task<bool> SetApprovedPriceAsync(string accountId, string id, decimal amount, string currency, CancellationToken cancellationToken);
}
