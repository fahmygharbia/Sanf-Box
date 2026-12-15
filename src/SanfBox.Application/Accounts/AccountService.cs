namespace SanfBox.Application.Accounts;

/// <summary>What a sign-in attempt produced.</summary>
public enum SignInOutcome
{
    /// <summary>Signed in.</summary>
    SignedIn,

    /// <summary>This email is not allowed, or the password is wrong. One answer for both, on purpose.</summary>
    Refused,

    /// <summary>The email is allowed but the typed password is too short to set on the first sign-in.</summary>
    PasswordTooShort,

    /// <summary>The account exists but has been deactivated.</summary>
    Deactivated,
}

public sealed record SignInResult(SignInOutcome Outcome, AccountRecord? Account);

/// <summary>
/// The one place that decides who may sign in. There is no registration: an account exists because its
/// email is the configured owner email or an admin allowed it, and the first sign-in sets the password.
/// </summary>
public sealed class AccountService
{
    private readonly IAccountStore _store;
    private readonly IPasswordHasher _hasher;
    private readonly AccountsOptions _options;

    public AccountService(IAccountStore store, IPasswordHasher hasher, AccountsOptions options)
    {
        _store = store;
        _hasher = hasher;
        _options = options;
    }

    public async Task<SignInResult> SignInAsync(string? email, string? password, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return new SignInResult(SignInOutcome.Refused, null);
        }

        var address = Normalise(email);
        var owner = string.IsNullOrWhiteSpace(_options.OwnerEmail) ? null : Normalise(_options.OwnerEmail!);
        var isOwner = owner is not null && string.Equals(address, owner, StringComparison.Ordinal);

        var account = await _store.FindAsync(address, cancellationToken).ConfigureAwait(false);

        if (account is null)
        {
            // Only the configured owner email can exist without an admin having allowed it.
            if (!isOwner)
            {
                return new SignInResult(SignInOutcome.Refused, null);
            }

            if (password.Length < _options.MinimumPasswordLength)
            {
                return new SignInResult(SignInOutcome.PasswordTooShort, null);
            }

            var created = await _store
                .CreateAsync(address, _hasher.Hash(password), AccountRole.Owner, _options.DefaultAllowance, cancellationToken)
                .ConfigureAwait(false);
            await _store.MarkSignedInAsync(created.Id, cancellationToken).ConfigureAwait(false);
            return new SignInResult(SignInOutcome.SignedIn, created with { LastSignInAt = DateTimeOffset.UtcNow });
        }

        if (!account.IsActive)
        {
            return new SignInResult(SignInOutcome.Deactivated, account);
        }

        // An allowed email that has never signed in: this is where its password is set.
        if (string.IsNullOrEmpty(account.PasswordHash))
        {
            if (password.Length < _options.MinimumPasswordLength)
            {
                return new SignInResult(SignInOutcome.PasswordTooShort, account);
            }

            await _store.SetPasswordAsync(account.Id, _hasher.Hash(password), cancellationToken).ConfigureAwait(false);
            account = account with { PasswordHash = "(set)" };
        }
        else if (!_hasher.Verify(password, account.PasswordHash))
        {
            return new SignInResult(SignInOutcome.Refused, null);
        }

        // Settings decide the owner, not the row: if the owner email is this account, it is the owner.
        if (isOwner && account.Role != AccountRole.Owner)
        {
            await _store.SetRoleAsync(account.Id, AccountRole.Owner, cancellationToken).ConfigureAwait(false);
            account = account with { Role = AccountRole.Owner };
        }

        await _store.MarkSignedInAsync(account.Id, cancellationToken).ConfigureAwait(false);
        return new SignInResult(SignInOutcome.SignedIn, account with { LastSignInAt = DateTimeOffset.UtcNow });
    }

    /// <summary>Allows an email: an account with no password yet, so only that address can set one.</summary>
    public async Task<AccountRecord> AllowAsync(string? email, AccountRole role, int? allowance, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@', StringComparison.Ordinal))
        {
            throw new ArgumentException("ده مش إيميل.", nameof(email));
        }

        var address = Normalise(email);
        if (string.Equals(address, Normalise(_options.OwnerEmail ?? string.Empty), StringComparison.Ordinal))
        {
            throw new InvalidOperationException("الإيميل ده بتاع المالك، ومش محتاج يتضاف.");
        }

        var existing = await _store.FindAsync(address, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
        {
            return existing;
        }

        return await _store
            .CreateAsync(address, string.Empty, role, allowance ?? _options.DefaultAllowance, cancellationToken)
            .ConfigureAwait(false);
    }

    private static string Normalise(string email) => email.Trim().ToLowerInvariant();
}
