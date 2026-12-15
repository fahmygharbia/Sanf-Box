namespace SanfBox.Application.Accounts;

/// <summary>
/// Where accounts live. A store answers by the normalised email, and it is the only thing that touches
/// the password hash.
/// </summary>
public interface IAccountStore
{
    Task<AccountRecord?> FindAsync(string email, CancellationToken cancellationToken);

    Task<AccountRecord?> FindByIdAsync(string id, CancellationToken cancellationToken);

    /// <summary>Sets how many builds the account may run. Admin-only at the endpoint, not here.</summary>
    Task SetAllowanceAsync(string id, int allowance, CancellationToken cancellationToken);

    Task<AccountRecord> CreateAsync(string email, string passwordHash, AccountRole role, int allowance, CancellationToken cancellationToken);

    Task SetPasswordAsync(string id, string passwordHash, CancellationToken cancellationToken);

    Task SetRoleAsync(string id, AccountRole role, CancellationToken cancellationToken);

    Task<IReadOnlyList<AccountRecord>> ListAsync(CancellationToken cancellationToken);

    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken);

    /// <summary>Records a successful sign-in. Never called for a refusal.</summary>
    Task MarkSignedInAsync(string id, CancellationToken cancellationToken);

    /// <summary>Counts one build against the account. Only called when a pack was actually built.</summary>
    Task CountBuildAsync(string id, CancellationToken cancellationToken);
}
