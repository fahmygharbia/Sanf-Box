using SanfBox.Domain.Channels;

namespace SanfBox.Application.Suppliers;

/// <summary>
/// One reading of a supplier's contacts: what the page published, when it was read, and where. A reading that found no
/// contacts is still a reading - "we read it and it publishes none" is a different fact from "we never read it", and only
/// the store can keep the two apart.
/// </summary>
public sealed record SupplierContactReading(
    string SupplierId,
    IReadOnlyList<SupplierContact> Contacts,
    DateTimeOffset ReadAt,
    string? SourceReference);

public interface ISupplierContactStore
{
    /// <summary>
    /// Stores what one reading found, replacing what that supplier's previous reading found. A page that stopped printing a
    /// number has stopped publishing it, so keeping the old one would show a contact the supplier no longer offers.
    /// </summary>
    Task SaveReadingAsync(
        string supplierId,
        IReadOnlyList<SupplierContact> contacts,
        DateTimeOffset readAt,
        string? sourceReference,
        CancellationToken cancellationToken);

    /// <summary>The newest reading for a supplier, or null when the supplier has never been read.</summary>
    Task<SupplierContactReading?> ReadAsync(string supplierId, CancellationToken cancellationToken);
}
