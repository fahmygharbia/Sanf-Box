using System.Security.Cryptography;
using System.Text;

namespace SanfBox.Infrastructure.Security;

/// <summary>
/// Encrypts a provider credential before it is stored, and decrypts it only when a call is about to be
/// made. The master key never lives in the database: it comes from configuration or the environment,
/// so a copy of the database alone opens nothing.
/// </summary>
public sealed class CredentialCipher
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _masterKey;

    public CredentialCipher(byte[] masterKey)
    {
        ArgumentNullException.ThrowIfNull(masterKey);
        if (masterKey.Length != 32)
        {
            throw new ArgumentException("The master key must be 32 bytes (AES-256).", nameof(masterKey));
        }

        _masterKey = masterKey;
    }

    /// <summary>Builds the cipher from a base64 key, which is how it arrives from configuration.</summary>
    public static CredentialCipher FromBase64(string base64Key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(base64Key);
        return new CredentialCipher(Convert.FromBase64String(base64Key));
    }

    /// <summary>nonce | tag | ciphertext, base64. A fresh nonce every time, so equal keys never look equal.</summary>
    public string Encrypt(string secret)
    {
        ArgumentException.ThrowIfNullOrEmpty(secret);

        var plain = Encoding.UTF8.GetBytes(secret);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_masterKey, TagSize);
        aes.Encrypt(nonce, plain, cipher, tag);

        var packed = new byte[NonceSize + TagSize + cipher.Length];
        nonce.CopyTo(packed, 0);
        tag.CopyTo(packed, NonceSize);
        cipher.CopyTo(packed, NonceSize + TagSize);

        return Convert.ToBase64String(packed);
    }

    /// <summary>The stored secret, or an exception when the value was changed or the key is wrong.</summary>
    public string Decrypt(string stored)
    {
        ArgumentException.ThrowIfNullOrEmpty(stored);

        var packed = Convert.FromBase64String(stored);
        if (packed.Length <= NonceSize + TagSize)
        {
            throw new CryptographicException("The stored credential is not in the expected shape.");
        }

        var nonce = packed.AsSpan(0, NonceSize);
        var tag = packed.AsSpan(NonceSize, TagSize);
        var cipher = packed.AsSpan(NonceSize + TagSize);
        var plain = new byte[cipher.Length];

        using var aes = new AesGcm(_masterKey, TagSize);
        aes.Decrypt(nonce, cipher, tag, plain);

        return Encoding.UTF8.GetString(plain);
    }

    /// <summary>What a screen may show: the last four characters, never the secret.</summary>
    public static string Mask(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        return secret.Length <= 4 ? new string('•', Math.Max(secret.Length, 4)) : new string('•', 8) + secret[^4..];
    }
}
