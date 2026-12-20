using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The directory on top of the tool's own database. Every rule that decides what may be read lives in
/// <see cref="Supplier"/> and <see cref="SupplierSource"/>; this store only loads, saves and appends the trail,
/// so the screen, the API and a build all apply the same rule.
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

        return suppliers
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
    }

    public async Task<DirectoryEntry?> FindBySourceAsync(string identityKey, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(identityKey))
        {
            return null;
        }

        await using var context = _contexts();
        var owner = await context.SupplierSources
            .AsNoTracking()
            .Where(source => source.IdentityKey == identityKey)
            .Select(source => source.SupplierId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (owner is null)
        {
            // A row written before a source value was canonicalised holds the key the older rule produced - a hyphen
            // kept where the channel parser drops it, for one. The key derived from the value the row stores is the
            // key being asked for, so the source is still found, and the row is repaired below when it is next written.
            var legacy = await LegacySourceAsync(context, identityKey, supplierId: null, cancellationToken).ConfigureAwait(false);
            owner = legacy?.SupplierId;
        }

        return owner is null ? null : await FindAsync(owner, cancellationToken).ConfigureAwait(false);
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

    public async Task<bool> IsHiddenAsync(string supplierId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(supplierId))
        {
            return false;
        }

        await using var context = _contexts();
        var recorded = await context.SupplierProfiles
            .AsNoTracking()
            .Where(profile => profile.SupplierId == supplierId)
            .Select(profile => (SupplierVisibility?)profile.Visibility)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return SupplierExposure.Withdrawn(recorded);
    }

    public async Task<SupplierSource?> AddSourceAsync(
        string supplierId,
        SourceKind kind,
        string value,
        SourceStatus status,
        DateTimeOffset? expiresAt,
        string? proposedBy,
        string? actor,
        string? reason,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        // The value is written in the one canonical form for its kind, and the identity key comes from that same
        // value: a handle typed as "@shop" is stored as "shop", so no screen that adds the at-sign back for the
        // reader can print it twice, and no manifest carries the doubled form to a buyer.
        if (!SourceIdentity.TryCanonical(kind, value, out var stored, out _))
        {
            return null;
        }

        var identity = SourceIdentity.Key(kind, stored);
        if (identity.Length == 0)
        {
            return null;
        }

        await using var context = _contexts();
        if (!await context.Suppliers.AnyAsync(row => row.Id == supplierId, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        // The identity key carries the kind, and is unique across all sources: one address of one kind is one
        // source. A second attempt is answered with the row that already holds it, never duplicated.
        var existing = await context.SupplierSources
            .AsNoTracking()
            .FirstOrDefaultAsync(row => row.IdentityKey == identity, cancellationToken)
            .ConfigureAwait(false);
        if (existing is not null)
        {
            return ToSource(existing);
        }

        // The same source added before the value was canonicalised holds a key the older rule produced. It is the same
        // source, so the add answers it rather than making a second row, and the row's key is brought to the canonical
        // form now so the next lookup finds it the fast way.
        var legacy = await LegacySourceAsync(context, identity, supplierId: null, cancellationToken, tracked: true).ConfigureAwait(false);
        if (legacy is not null)
        {
            legacy.IdentityKey = identity;
            legacy.Value = stored;
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return ToSource(legacy);
        }

        var now = _clock.GetUtcNow();
        var row = new SupplierSourceRow
        {
            Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            SupplierId = supplierId,
            Kind = kind,
            Value = stored,
            IdentityKey = identity,
            Status = status,
            ProposedBy = proposedBy,
            QualifiedAt = status == SourceStatus.Qualified ? StoredMoment.Of(now) : null,
            ExpiresAt = expiresAt is { } ends ? StoredMoment.Of(ends) : null,
            CreatedAt = StoredMoment.Of(now),
        };

        context.SupplierSources.Add(row);
        AddAudit(context, supplierId, "source-added", identity, actor, reason, now);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToSource(row);
    }

    public async Task<SourceChange> SetSourceStatusAsync(
        string supplierId,
        string identityKey,
        SourceStatus status,
        DateTimeOffset? expiresAt,
        bool reauthorising,
        string? actor,
        string? reason,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        await using var context = _contexts();
        var row = await context.SupplierSources
            .FirstOrDefaultAsync(source => source.SupplierId == supplierId && source.IdentityKey == identityKey, cancellationToken)
            .ConfigureAwait(false);
        if (row is null)
        {
            // The screen sends the canonical key, which a row written before that form existed does not hold.
            row = await LegacySourceAsync(context, identityKey, supplierId, cancellationToken, tracked: true).ConfigureAwait(false);
            if (row is null)
            {
                return SourceChange.Missing;
            }

            row.IdentityKey = identityKey;
        }

        // Revocation is a separate event: nothing in the system moves a revoked source back, so the caller has to say
        // that leaving it is what it means. The domain decides; the store only asks it.
        if (!SourceAuthorization.MayMoveTo(row.Status, status, reauthorising))
        {
            return SourceChange.Refused;
        }

        var now = _clock.GetUtcNow();
        var wasRevoked = row.Status == SourceStatus.Revoked;
        row.Status = status;
        row.QualifiedAt = status == SourceStatus.Qualified ? StoredMoment.Of(now) : null;
        row.ExpiresAt = expiresAt is { } ends ? StoredMoment.Of(ends) : null;
        AddAudit(
            context,
            supplierId,
            wasRevoked && reauthorising ? "source-reauthorised" : ActionFor(status),
            identityKey,
            actor,
            reason,
            now);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return SourceChange.Changed;
    }

    public async Task<bool> SetVisibilityAsync(
        string supplierId,
        SupplierVisibility visibility,
        string? actor,
        string? reason,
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

        var now = _clock.GetUtcNow();
        profile.Visibility = visibility;
        profile.UpdatedAt = StoredMoment.Of(now);
        profile.UpdatedBy = actor;

        // Hiding and unhiding are the two changes the plan names, so both leave a row with the actor and reason.
        AddAudit(context, supplierId, visibility == SupplierVisibility.Visible ? "supplier-shown" : "supplier-hidden", null, actor, reason, now);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<IReadOnlyList<SupplierAudit>> AuditAsync(string supplierId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(supplierId);

        await using var context = _contexts();
        var rows = await context.SupplierAudits
            .AsNoTracking()
            .Where(row => row.SupplierId == supplierId)
            .OrderByDescending(row => row.At)
            .Take(200)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(row => new SupplierAudit(row.Action, row.SourceIdentityKey, row.Actor, row.Reason, row.At))];
    }

    private static string ActionFor(SourceStatus status) => status switch
    {
        SourceStatus.Qualified => "source-qualified",
        SourceStatus.Denied => "source-denied",
        SourceStatus.Paused => "source-paused",
        SourceStatus.Expired => "source-expired",
        SourceStatus.Revoked => "source-revoked",
        _ => "source-proposed",
    };

    /// <summary>Appends one row. The actor is never empty: an unattributed change is not a trail.</summary>
    private static void AddAudit(
        SanfBoxDbContext context,
        string supplierId,
        string action,
        string? sourceIdentityKey,
        string? actor,
        string? reason,
        DateTimeOffset at) =>
        context.SupplierAudits.Add(new SupplierAuditRow
        {
            Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            SupplierId = supplierId,
            Action = action,
            SourceIdentityKey = sourceIdentityKey,
            Actor = string.IsNullOrWhiteSpace(actor) ? "system" : actor,
            Reason = reason,
            At = StoredMoment.Of(at),
        });

    /// <summary>
    /// A row whose stored key was produced by the older rule: the key derived from the value it holds is the one asked
    /// for, even though the column says something else. The kind is read off the key, so the scan is one kind's rows
    /// and not the whole table. When <paramref name="tracked"/> is set the row comes back attached, so the caller can
    /// write the canonical key onto it in the same save.
    /// </summary>
    private static async Task<SupplierSourceRow?> LegacySourceAsync(
        SanfBoxDbContext context,
        string identityKey,
        string? supplierId,
        CancellationToken cancellationToken,
        bool tracked = false)
    {
        var kind = identityKey.StartsWith("telegram:", StringComparison.Ordinal)
            ? SourceKind.TelegramChannel
            : identityKey.StartsWith("website:", StringComparison.Ordinal)
                ? SourceKind.Website
                : (SourceKind?)null;

        if (kind is null)
        {
            return null;
        }

        var query = tracked ? context.SupplierSources : context.SupplierSources.AsNoTracking();
        var rows = await query
            .Where(row => row.Kind == kind && (supplierId == null || row.SupplierId == supplierId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.FirstOrDefault(row =>
            string.Equals(SourceIdentity.Key(row.Kind, row.Value), identityKey, StringComparison.Ordinal)
            && !string.Equals(row.IdentityKey, identityKey, StringComparison.Ordinal));
    }

    private static SupplierSource ToSource(SupplierSourceRow row) =>
        // A row written before the value was canonicalised still holds what was typed, so the read answers the
        // canonical value through the same function the write uses.
        new(row.Kind, SourceIdentity.Canonical(row.Kind, row.Value), row.Status, row.ProposedBy, row.QualifiedAt, row.ExpiresAt);
}
