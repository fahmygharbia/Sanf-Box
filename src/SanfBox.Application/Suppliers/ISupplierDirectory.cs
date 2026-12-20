using SanfBox.Domain.Suppliers;

namespace SanfBox.Application.Suppliers;

/// <summary>What happened to a requested change of a source's authorization.</summary>
public enum SourceChange
{
    /// <summary>It was made, and the trail has a row for it.</summary>
    Changed,

    /// <summary>That source is not on that supplier.</summary>
    Missing,

    /// <summary>The move is not allowed: a revoked source is only left by a re-authorization that says it is one.</summary>
    Refused,
}

/// <summary>One change to a supplier, with who did it, why, and when.</summary>
public sealed record SupplierAudit(string Action, string? SourceIdentityKey, string Actor, string? Reason, DateTimeOffset At);

/// <summary>One supplier as the directory sees it: who it is, how visible, and every source it has.</summary>
public sealed record DirectoryEntry(
    string SupplierId,
    string Title,
    SupplierVisibility Visibility,
    IReadOnlyList<SupplierSource> Sources,
    IReadOnlyList<string> Tags,
    string? Category,
    string? Geography)
{
    /// <summary>The same entry as the domain supplier, so the reading rules are applied in one place.</summary>
    public Supplier ToSupplier() => new(SupplierId, Title, Visibility, Sources, Tags, Category, Geography);
}

/// <summary>
/// The directory: every supplier with its sources and its visibility. A supplier is one row however many
/// sources it has, and a source is one row however many ways its address was typed.
/// </summary>
public interface ISupplierDirectory
{
    /// <summary>Every supplier. <paramref name="visibleOnly"/> is what the public surface asks for.</summary>
    Task<IReadOnlyList<DirectoryEntry>> ListAsync(bool visibleOnly, CancellationToken cancellationToken);

    Task<DirectoryEntry?> FindAsync(string supplierId, CancellationToken cancellationToken);

    /// <summary>
    /// True when somebody recorded this supplier as hidden - the question every read that exposes its offers asks. A
    /// supplier with no profile has never been hidden and answers false here, even though the public directory leaves it
    /// out: that list shows only what was made visible, and the account's own catalogue drops only what was withdrawn.
    /// </summary>
    Task<bool> IsHiddenAsync(string supplierId, CancellationToken cancellationToken);

    /// <summary>
    /// The supplier that owns a source with this identity key, or null when the directory does not know that source.
    /// A build asks this before it reads anything: a hidden supplier or a denied source stops it there.
    /// </summary>
    Task<DirectoryEntry?> FindBySourceAsync(string identityKey, CancellationToken cancellationToken);

    /// <summary>
    /// Adds a source, or answers the one that already holds this identity. A channel typed six ways, or a
    /// website typed four ways, cannot become six or four sources.
    /// </summary>
    Task<SupplierSource?> AddSourceAsync(
        string supplierId,
        SourceKind kind,
        string value,
        SourceStatus status,
        DateTimeOffset? expiresAt,
        string? proposedBy,
        string? actor,
        string? reason,
        CancellationToken cancellationToken);

    /// <summary>
    /// Qualifies, denies, pauses, expires or revokes one source. <paramref name="expiresAt"/> is the end of the
    /// authorization, or null for none; it is set for every status so that renewing a source is one call.
    /// <paramref name="reauthorising"/> is the caller stating that leaving a revoked source is what it means to do.
    /// </summary>
    Task<SourceChange> SetSourceStatusAsync(
        string supplierId,
        string identityKey,
        SourceStatus status,
        DateTimeOffset? expiresAt,
        bool reauthorising,
        string? actor,
        string? reason,
        CancellationToken cancellationToken);

    /// <summary>Hides or shows a supplier. Hiding is not deletion, and it takes effect in the API, not only the screen.</summary>
    Task<bool> SetVisibilityAsync(
        string supplierId,
        SupplierVisibility visibility,
        string? actor,
        string? reason,
        CancellationToken cancellationToken);

    /// <summary>The trail for one supplier, newest first. Append-only: nothing here is ever rewritten.</summary>
    Task<IReadOnlyList<SupplierAudit>> AuditAsync(string supplierId, CancellationToken cancellationToken);
}
