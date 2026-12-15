namespace SanfBox.Application.Accounts;

/// <summary>
/// What an account may do. Owner is the one account that cannot be removed or demoted, and it is the
/// account named by the owner email in the app's settings - never whichever account happened to sign
/// in first.
/// </summary>
public enum AccountRole
{
    /// <summary>Builds packs and reads suppliers. No admin surface.</summary>
    User,

    /// <summary>Everything a user can do, plus the admin surface.</summary>
    Admin,

    /// <summary>The account named in settings. Cannot be removed, demoted or deactivated.</summary>
    Owner,
}
