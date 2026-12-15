namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One provider's credential, stored encrypted. The row keeps the ciphertext and the masked tail so a
/// screen can show what is stored without ever holding the secret.
/// </summary>
public sealed class ProviderCredential
{
    /// <summary>Which provider: gemini, cloudflare, or any other source that needs a key.</summary>
    public required string Provider { get; set; }

    /// <summary>What <see cref="Security.CredentialCipher"/> wrote. The plain value is never stored.</summary>
    public required string CipherText { get; set; }

    /// <summary>Last four characters only, for the screen.</summary>
    public required string MaskedTail { get; set; }

    /// <summary>The model the person picked for this provider, or null while none is picked.</summary>
    public string? SelectedModel { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
