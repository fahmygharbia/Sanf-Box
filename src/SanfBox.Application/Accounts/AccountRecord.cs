namespace SanfBox.Application.Accounts;

/// <summary>One account, as the store keeps it. The password hash never leaves the store's own code.</summary>
public sealed record AccountRecord(
    string Id,
    string Email,
    AccountRole Role,
    string PasswordHash,
    int Allowance,
    int Used,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastSignInAt = null)
{
    public int Remaining => Math.Max(0, Allowance - Used);

    /// <summary>
    /// Whether a build may run. The owner is never refused and has no counter, so the number on that row
    /// is history rather than a budget; everyone else stops at zero.
    /// </summary>
    public bool CanBuild => Role == AccountRole.Owner || Remaining > 0;

    public bool IsAdmin => Role is AccountRole.Owner or AccountRole.Admin;
}
