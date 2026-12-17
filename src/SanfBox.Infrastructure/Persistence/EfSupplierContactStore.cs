using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Channels;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>The contact readings on top of the tool's own database.</summary>
public sealed class EfSupplierContactStore : ISupplierContactStore
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfSupplierContactStore(Func<SanfBoxDbContext> contexts)
    {
        _contexts = contexts;
    }

    public async Task SaveReadingAsync(
        string supplierId,
        IReadOnlyList<SupplierContact> contacts,
        DateTimeOffset readAt,
        string? sourceReference,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);
        ArgumentNullException.ThrowIfNull(contacts);

        await using var context = _contexts();

        // One reading replaces the last one: the row is the page's current answer, not a history of it.
        var previous = await context.SupplierContacts
            .Where(row => row.SupplierId == supplierId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        context.SupplierContacts.RemoveRange(previous);

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var contact in contacts)
        {
            if (string.IsNullOrWhiteSpace(contact.Value) || !seen.Add(contact.Kind + ":" + contact.Value))
            {
                continue;
            }

            context.SupplierContacts.Add(new SupplierContactRow
            {
                Id = Guid.NewGuid().ToString("N"),
                SupplierId = supplierId,
                Kind = contact.Kind,
                Value = contact.Value,
                ReadAt = readAt,
                SourceReference = sourceReference,
            });
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<SupplierContactReading?> ReadAsync(string supplierId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        await using var context = _contexts();
        var rows = await context.SupplierContacts
            .AsNoTracking()
            .Where(row => row.SupplierId == supplierId)
            .OrderBy(row => row.Kind)
            .ThenBy(row => row.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (rows.Count == 0)
        {
            return null;
        }

        var readAt = rows.Max(row => row.ReadAt);
        return new SupplierContactReading(
            supplierId,
            [.. rows.Select(row => new SupplierContact(row.Kind, row.Value))],
            readAt,
            rows[0].SourceReference);
    }
}
