namespace SanfBox.Application.Ports;

/// <summary>What a screen may know about a stored credential: which provider, its masked tail, when it changed.</summary>
public sealed record ProviderCredentialState(string Provider, string MaskedTail, DateTimeOffset UpdatedAt, string? SelectedModel = null);

/// <summary>
/// Where provider credentials live. The value goes in encrypted and comes back only for the call that
/// needs it; nothing that reads this store for a screen ever sees the secret.
/// </summary>
public interface IProviderCredentialStore
{
    /// <summary>The secret, decrypted, for the call about to be made. Null when none is stored.</summary>
    Task<string?> SecretAsync(string provider, CancellationToken cancellationToken);

    /// <summary>Stores or replaces one provider's secret. The plain value never reaches the database.</summary>
    Task SaveAsync(string provider, string secret, CancellationToken cancellationToken);

    /// <summary>Every provider that has a credential, masked, for the admin screen.</summary>
    Task<IReadOnlyList<ProviderCredentialState>> ListAsync(CancellationToken cancellationToken);

    /// <summary>The model picked for this provider, or null while none is picked.</summary>
    Task<string?> SelectedModelAsync(string provider, CancellationToken cancellationToken);

    /// <summary>Remembers the model picked for this provider. The model itself is checked elsewhere.</summary>
    Task SaveSelectedModelAsync(string provider, string model, CancellationToken cancellationToken);
}
