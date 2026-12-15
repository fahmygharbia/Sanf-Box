using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>The supplier store on top of the tool's own database.</summary>
public sealed class EfSupplierStore : ISupplierStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;

    public EfSupplierStore(Func<SanfBoxDbContext> contexts, TimeProvider clock)
    {
        _contexts = contexts;
        _clock = clock;
    }

    public async Task<IReadOnlyList<SupplierRecord>> ListAsync(SupplierKind? kind, string? tag, string? query, CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var rows = context.Suppliers.AsNoTracking().Include(supplier => supplier.Tags).AsQueryable();

        if (kind is { } wanted)
        {
            rows = rows.Where(supplier => supplier.Kind == wanted);
        }

        if (!string.IsNullOrWhiteSpace(tag))
        {
            var wantedTag = tag.Trim().ToLowerInvariant();
            rows = rows.Where(supplier => supplier.Tags.Any(entry => entry.Tag == wantedTag));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var text = query.Trim();
            rows = rows.Where(supplier => supplier.Title.Contains(text) || supplier.Value.Contains(text));
        }

        var list = await rows.OrderBy(supplier => supplier.Title).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. list.Select(ToRecord)];
    }

    public async Task<SupplierRecord?> FindAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Suppliers
            .AsNoTracking()
            .Include(supplier => supplier.Tags)
            .FirstOrDefaultAsync(supplier => supplier.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToRecord(row);
    }

    public async Task<SupplierRecord> CreateAsync(SupplierKind kind, string value, string title, IReadOnlyList<string> tags, string createdBy, CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var row = new Supplier
        {
            Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            Kind = kind,
            Value = value,
            Title = title,
            CreatedAt = _clock.GetUtcNow(),
            CreatedBy = createdBy,
            Tags = [.. Normalise(tags).Select(tag => new SupplierTag { SupplierId = string.Empty, Tag = tag })],
        };

        foreach (var tag in row.Tags)
        {
            tag.SupplierId = row.Id;
        }

        context.Suppliers.Add(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToRecord(row);
    }

    public async Task<SupplierRecord?> UpdateAsync(string id, string title, IReadOnlyList<string> tags, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Suppliers
            .Include(supplier => supplier.Tags)
            .FirstOrDefaultAsync(supplier => supplier.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return null;
        }

        row.Title = title;
        context.SupplierTags.RemoveRange(row.Tags);
        row.Tags = [.. Normalise(tags).Select(tag => new SupplierTag { SupplierId = row.Id, Tag = tag })];

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToRecord(row);
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Suppliers
            .Include(supplier => supplier.Tags)
            .FirstOrDefaultAsync(supplier => supplier.Id == id, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return false;
        }

        context.Suppliers.Remove(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static IReadOnlyList<string> Normalise(IReadOnlyList<string> tags) =>
        [.. tags.Select(tag => tag.Trim().ToLowerInvariant()).Where(tag => tag.Length > 0).Distinct(StringComparer.Ordinal)];

    private static SupplierRecord ToRecord(Supplier row) =>
        new(row.Id, row.Kind, row.Value, row.Title, [.. row.Tags.Select(tag => tag.Tag)], row.CreatedAt, row.CreatedBy);
}
