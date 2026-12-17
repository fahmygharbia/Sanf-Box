using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Packaging;
using SanfBox.Domain.Packaging;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// Package drafts in the product's own database. The version is per account and per supplier: the first draft for a supplier is
/// version one, and a later one is the next number, so a package that was sent can always be pointed at by the number it carried.
/// </summary>
public sealed class EfPackageDrafts : IPackageDraftStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;

    public EfPackageDrafts(Func<SanfBoxDbContext> contexts, TimeProvider clock)
    {
        _contexts = contexts;
        _clock = clock;
    }

    public async Task<PackageDraft> CreateAsync(
        string accountId,
        string? supplierId,
        IReadOnlyList<string> formats,
        int? rowCap,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentNullException.ThrowIfNull(formats);

        await using var context = _contexts();

        var supplierKey = PackageSupplierKey.For(supplierId);

        var lastVersion = await context.PackageDrafts
            .Where(row => row.AccountId == accountId && row.SupplierKey == supplierKey)
            .Select(row => (int?)row.Version)
            .MaxAsync(cancellationToken)
            .ConfigureAwait(false);

        var draft = new PackageDraftRow
        {
            Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            AccountId = accountId,
            SupplierId = supplierId,
            SupplierKey = supplierKey,
            Formats = string.Join(',', formats),
            RowCap = rowCap,
            Version = (lastVersion ?? 0) + 1,
            CreatedAt = _clock.GetUtcNow(),
        };

        context.PackageDrafts.Add(draft);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ToDomain(draft);
    }

    public async Task<IReadOnlyList<PackageDraft>> ListAsync(string accountId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();

        var rows = await context.PackageDrafts
            .AsNoTracking()
            .Where(row => row.AccountId == accountId)
            .OrderByDescending(row => row.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(ToDomain).ToList();
    }

    public async Task<PackageDraft?> FindAsync(string accountId, string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();

        var row = await context.PackageDrafts
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.AccountId == accountId && candidate.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToDomain(row);
    }

    private static PackageDraft ToDomain(PackageDraftRow row) => new(
        row.Id,
        row.AccountId,
        row.SupplierId,
        row.Formats.Split(',', StringSplitOptions.RemoveEmptyEntries),
        row.RowCap,
        row.Version,
        row.CreatedAt);
}
