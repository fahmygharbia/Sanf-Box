using SanfBox.Application.Accounts;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One account. There is no registration: a row exists because its email was allowed (or is the owner
/// email in settings), and the password hash is set the first time that person signs in.
/// </summary>
public sealed class Account
{
    public required string Id { get; set; }

    /// <summary>Lower-cased and trimmed, so one address is one account.</summary>
    public required string Email { get; set; }

    /// <summary>ASP.NET PasswordHasher output. Never a reversible value, never logged.</summary>
    public required string PasswordHash { get; set; }

    public AccountRole Role { get; set; }

    /// <summary>How many builds this account may run.</summary>
    public int Allowance { get; set; }

    /// <summary>How many builds it has run, counted only when a pack was actually built.</summary>
    public int Used { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When this account last signed in successfully, or null while it never has.</summary>
    public DateTimeOffset? LastSignInAt { get; set; }
}

/// <summary>A single-use reset link, kept as a hash. The raw token is only ever in the email.</summary>
public sealed class PasswordResetToken
{
    public required string Id { get; set; }

    public required string AccountId { get; set; }

    public required string TokenHash { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }
}
