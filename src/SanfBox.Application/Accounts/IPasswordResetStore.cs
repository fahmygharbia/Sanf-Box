namespace SanfBox.Application.Accounts;

/// <summary>One reset token, stored as a hash: the raw token exists only in the link that was mailed.</summary>
public sealed record PasswordResetTokenRecord(string Id, string AccountId, string TokenHash, DateTimeOffset ExpiresAt, DateTimeOffset? UsedAt);

/// <summary>Where reset tokens live. A token is single use and short lived.</summary>
public interface IPasswordResetStore
{
    Task CreateAsync(string accountId, string tokenHash, DateTimeOffset expiresAt, CancellationToken cancellationToken);

    /// <summary>Marks the token used and returns the account it belonged to, or null when it is not valid.</summary>
    Task<string?> ConsumeAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Invalidates every outstanding token of an account, so only the newest link works.</summary>
    Task ClearAsync(string accountId, CancellationToken cancellationToken);
}
