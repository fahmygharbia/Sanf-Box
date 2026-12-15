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

    public bool IsAdmin => Role is AccountRole.Owner or AccountRole.Admin;
}
