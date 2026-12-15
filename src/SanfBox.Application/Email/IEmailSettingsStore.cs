namespace SanfBox.Application.Email;

/// <summary>Where the sending settings live. The secret goes in encrypted and never comes back out.</summary>
public interface IEmailSettingsStore
{
    Task<IReadOnlyList<EmailSettings>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The one that is active, or null when none is. Without one, nothing can be sent.</summary>
    Task<EmailSettings?> ActiveAsync(CancellationToken cancellationToken);

    /// <summary>Saves or replaces one provider. A null secret leaves the stored one untouched.</summary>
    Task<EmailSettings> SaveAsync(EmailSettingsDraft draft, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(string id, CancellationToken cancellationToken);

    /// <summary>The decrypted secret, only for the call that is about to send.</summary>
    Task<string?> SecretAsync(string id, CancellationToken cancellationToken);
}

/// <summary>What the admin screen posts when it adds or edits a provider.</summary>
public sealed record EmailSettingsDraft(
    EmailProviderKind Kind,
    string Name,
    string? Host,
    int? Port,
    string? UserName,
    string? Secret,
    string FromAddress,
    bool IsActive);
