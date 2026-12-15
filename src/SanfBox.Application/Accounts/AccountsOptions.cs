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

    /// <summary>
    /// A try is spent only when a pack produced products. A channel that answered with nothing usable
    /// costs nothing, because there is nothing to look at.
    /// </summary>
    public bool ChargeOnlyWhenProducts { get; set; } = true;

    /// <summary>How long a download link stays valid, in hours.</summary>
    public int DownloadLinkLifetimeHours { get; set; } = 24;

    /// <summary>How long a supplier's cached pack is served before it is pulled again, in hours.</summary>
    public int SupplierCacheHours { get; set; } = 24;

    /// <summary>How long a password reset link stays valid, in hours.</summary>
    public int ResetLinkLifetimeHours { get; set; } = 2;

    /// <summary>Where the reset link points. The screen's own address, not the API's.</summary>
    public string ResetLinkBase { get; set; } = "http://localhost:5210/reset";
}
