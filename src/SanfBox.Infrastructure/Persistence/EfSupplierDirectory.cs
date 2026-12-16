using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The directory on top of the tool's own database. Every rule that decides what may be read lives in
/// <see cref="Supplier"/> and <see cref="SupplierSource"/>; this store only loads and saves, so the screen, the
/// API and a build all apply the same rule.
/// </summary>
public sealed class EfSupplierDirectory : ISupplierDirectory
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;

    public EfSupplierDirectory(Func<SanfBoxDbContext> contexts, TimeProvider clock)
    {
        _contexts = contexts;
        _clock = clock;
    }

    public async Task<IReadOnlyList<DirectoryEntry>> ListAsync(bool visibleOnly, CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var suppliers = await context.Suppliers.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var profiles = await context.SupplierProfiles.AsNoTracking().ToDictionaryAsync(profile => profile.SupplierId, cancellationToken).ConfigureAwait(false);
        var sources = await context.SupplierSources.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var tags = await context.SupplierTags.AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);

        var entries = suppliers
            .Select(supplier =>
            {
                profiles.TryGetValue(supplier.Id, out var profile);
                return new DirectoryEntry(
                    supplier.Id,
                    supplier.Title,
                    profile?.Visibility ?? SupplierVisibility.Hidden,
                    sources.Where(source => source.SupplierId == supplier.Id).Select(ToSource).ToList(),
                    tags.Where(tag => tag.SupplierId == supplier.Id).Select(tag => tag.Tag).ToList(),
                    profile?.Category,
                    profile?.Geography);
            })
            .Where(entry => !visibleOnly || entry.Visibility == SupplierVisibility.Visible)
            .ToList();

        return entries;
    }

    public async Task<DirectoryEntry?> FindAsync(string supplierId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        await using var context = _contexts();
        var supplier = await context.Suppliers.AsNoTracking().FirstOrDefaultAsync(row => row.Id == supplierId, cancellationToken).ConfigureAwait(false);
        if (supplier is null)
        {
            return null;
        }

        var profile = await context.SupplierProfiles.AsNoTracking().FirstOrDefaultAsync(row => row.SupplierId == supplierId, cancellationToken).ConfigureAwait(false);
        var sources = await context.SupplierSources.AsNoTracking().Where(row => row.SupplierId == supplierId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var tags = await context.SupplierTags.AsNoTracking().Where(row => row.SupplierId == supplierId).Select(row => row.Tag).ToListAsync(cancellationToken).ConfigureAwait(false);

        return new DirectoryEntry(
            supplier.Id,
            supplier.Title,
            profile?.Visibility ?? SupplierVisibility.Hidden,
            sources.Select(ToSource).ToList(),
            tags,
            profile?.Category,
            profile?.Geography);
    }

    public async Task<SupplierSource?> AddSourceAsync(
        string supplierId,
        SourceKind kind,
        string value,
        SourceStatus status,
        string? proposedBy,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        var identity = SourceIdentity.Key(kind, value);
        if (identity.Length == 0)
        {
            return null;
        }

        await using var context = _contexts();
        if (!await context.Suppliers.AnyAsync(row => row.Id == supplierId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        // The identity key is the dedup: a source that already exists is answered, never duplicated - even when
        // it hangs off another supplier, because one address is one source.
        var existing = await context.SupplierSources
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.IdentityKey == identity, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            return ToSource(existing);
        }

        var now = _clock.GetUtcNow();
        var row = new SupplierSourceRow
        {
            Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            SupplierId = supplierId,
            Kind = kind,
            Value = value.Trim(),
            IdentityKey = identity,
            Status = status,
            ProposedBy = proposedBy,
            QualifiedAt = status == SourceStatus.Qualified ? now : null,
            CreatedAt = now,
        };

        context.SupplierSources.Add(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToSource(row);
    }

    public async Task<bool> SetSourceStatusAsync(
        string supplierId,
        string identityKey,
        SourceStatus status,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        await using var context = _contexts();
        var row = await context.SupplierSources
            .FirstOrDefaultAsync(source => source.SupplierId == supplierId && source.IdentityKey == identityKey, cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
        {
            return false;
        }

        row.Status = status;
        row.QualifiedAt = status == SourceStatus.Qualified ? _clock.GetUtcNow() : null;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> SetVisibilityAsync(
        string supplierId,
        SupplierVisibility visibility,
        string? by,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        await using var context = _contexts();
        if (!await context.Suppliers.AnyAsync(row => row.Id == supplierId, cancellationToken).ConfigureAwait(false))
        {
            return false;
        }

        var profile = await context.SupplierProfiles.FirstOrDefaultAsync(row => row.SupplierId == supplierId, cancellationToken).ConfigureAwait(false);
        if (profile is null)
        {
            profile = new SupplierProfile { SupplierId = supplierId };
            context.SupplierProfiles.Add(profile);
        }

        profile.Visibility = visibility;
        profile.UpdatedAt = _clock.GetUtcNow();
        profile.UpdatedBy = by;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static SupplierSource ToSource(SupplierSourceRow row) =>
        new(row.Kind, row.Value, row.Status, row.ProposedBy, row.QualifiedAt);
}
