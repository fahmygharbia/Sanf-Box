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

        // One reading replaces the last one: the row is the page's current answer, not a history of it. A contact somebody typed by hand is
        // not the page's answer, so it is left alone - otherwise the next read of a supplier would quietly delete what the operator recorded.
        var previous = await context.SupplierContacts
            .Where(row => row.SupplierId == supplierId && row.RecordedBy == null)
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
            .Where(row => row.SupplierId == supplierId && row.RecordedBy == null)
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

    public async Task<IReadOnlyList<TypedSupplierContact>> TypedAsync(string supplierId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        await using var context = _contexts();
        var rows = await context.SupplierContacts
            .AsNoTracking()
            .Where(row => row.SupplierId == supplierId && row.RecordedBy != null)
            .OrderBy(row => row.Kind)
            .ThenBy(row => row.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. rows.Select(row => new TypedSupplierContact(
                new SupplierContact(row.Kind, row.Value),
                row.RecordedBy!,
                row.RecordedAt ?? row.ReadAt)),
        ];
    }

    public async Task AddTypedAsync(
        string supplierId,
        SupplierContact contact,
        string recordedBy,
        DateTimeOffset recordedAt,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);
        ArgumentNullException.ThrowIfNull(contact);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordedBy);

        await using var context = _contexts();

        // The same contact recorded twice is one contact: the row is found by what it is, and recording it again only says who did it last.
        var existing = await context.SupplierContacts
            .Where(row => row.SupplierId == supplierId
                && row.RecordedBy != null
                && row.Kind == contact.Kind
                && row.Value == contact.Value)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (existing is not null)
        {
            existing.RecordedBy = recordedBy;
            existing.RecordedAt = recordedAt;
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return;
        }

        context.SupplierContacts.Add(new SupplierContactRow
        {
            Id = Guid.NewGuid().ToString("N"),
            SupplierId = supplierId,
            Kind = contact.Kind,
            Value = contact.Value,
            ReadAt = recordedAt,
            SourceReference = null,
            RecordedBy = recordedBy,
            RecordedAt = recordedAt,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> RemoveTypedAsync(string supplierId, ContactKind kind, string value, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        await using var context = _contexts();
        var removed = await context.SupplierContacts
            .Where(row => row.SupplierId == supplierId && row.RecordedBy != null && row.Kind == kind && row.Value == value)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        return removed > 0;
    }
}
