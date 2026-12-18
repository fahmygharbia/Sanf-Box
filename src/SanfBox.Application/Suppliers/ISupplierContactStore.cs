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

/// <summary>A contact somebody recorded by hand, with who did it and when - a fact about the supplier that no reading produced.</summary>
public sealed record TypedSupplierContact(SupplierContact Contact, string RecordedBy, DateTimeOffset RecordedAt);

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

    /// <summary>The contacts somebody recorded by hand, which a later reading never replaces.</summary>
    Task<IReadOnlyList<TypedSupplierContact>> TypedAsync(string supplierId, CancellationToken cancellationToken);

    /// <summary>
    /// Records one contact by hand. The same kind and value twice is the same contact, so a second recording updates who recorded it rather
    /// than adding a duplicate row.
    /// </summary>
    Task AddTypedAsync(string supplierId, SupplierContact contact, string recordedBy, DateTimeOffset recordedAt, CancellationToken cancellationToken);

    /// <summary>Removes a contact somebody recorded by hand. A reading is not removable this way: the next read would put it back.</summary>
    Task<bool> RemoveTypedAsync(string supplierId, ContactKind kind, string value, CancellationToken cancellationToken);
}
