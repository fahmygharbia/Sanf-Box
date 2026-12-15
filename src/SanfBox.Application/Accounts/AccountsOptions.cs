namespace SanfBox.Application.Accounts;

/// <summary>
/// Who the owner is, and what a new account may build. The owner is named here in settings and nowhere
/// else: it is never "whoever signed in first", because that hands the platform to the first person who
/// reaches the URL.
/// </summary>
public sealed class AccountsOptions
{
    public const string SectionName = "Accounts";

    /// <summary>The one email that signs in as the owner. Required: with none, the app refuses to serve.</summary>
    public string? OwnerEmail { get; set; }

    /// <summary>Builds a newly allowed account may run before an admin raises it.</summary>
    public int DefaultAllowance { get; set; } = 30;

    /// <summary>The shortest password the first sign-in accepts.</summary>
    public int MinimumPasswordLength { get; set; } = 8;
}
