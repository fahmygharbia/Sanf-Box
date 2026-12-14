using System.Security.Cryptography;
using SanfBox.Infrastructure.Security;

namespace SanfBox.Tests.Integration;

/// <summary>
/// The credential cipher: what is stored is encrypted, only the right key opens it, and nothing a screen
/// sees is the secret. A hashed key would pass none of these, which is why it is not a hash.
/// </summary>
public sealed class CredentialCipherTests
{
    private static CredentialCipher Cipher() => new(RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void ASecretComesBackExactlyAsItWentIn()
    {
        var cipher = Cipher();
        const string secret = "AIzaSyD-example-key-that-must-round-trip";

        var stored = cipher.Encrypt(secret);

        Assert.NotEqual(secret, stored);
        Assert.DoesNotContain(secret, stored, StringComparison.Ordinal);
        Assert.Equal(secret, cipher.Decrypt(stored));
    }

    [Fact]
    public void TheSameSecretNeverLooksTheSameTwice()
    {
        var cipher = Cipher();
        var first = cipher.Encrypt("token-1234567890");
        var second = cipher.Encrypt("token-1234567890");

        Assert.NotEqual(first, second);
        Assert.Equal("token-1234567890", cipher.Decrypt(first));
        Assert.Equal("token-1234567890", cipher.Decrypt(second));
    }

    [Fact]
    public void AKeyHeldElsewhereIsWhatOpensTheRow()
    {
        var stored = Cipher().Encrypt("token-1234567890");

        // A database copy plus a different master key is worth nothing.
        Assert.ThrowsAny<CryptographicException>(() => Cipher().Decrypt(stored));
    }

    [Fact]
    public void ATamperedRowIsRefusedInsteadOfReturningSomethingElse()
    {
        var cipher = Cipher();
        var stored = Convert.FromBase64String(cipher.Encrypt("token-1234567890"));
        stored[^1] ^= 0xFF;

        Assert.ThrowsAny<CryptographicException>(() => cipher.Decrypt(Convert.ToBase64String(stored)));
    }

    [Fact]
    public void WhatAScreenSeesIsOnlyTheTail()
    {
        var masked = CredentialCipher.Mask("AIzaSyD-example-key-9f2c");

        Assert.EndsWith("9f2c", masked, StringComparison.Ordinal);
        Assert.DoesNotContain("AIzaSyD", masked, StringComparison.Ordinal);
        Assert.Equal(masked.Length - 4, masked[..^4].Count(character => character == '•'));
    }

    [Fact]
    public void AMasterKeyThatIsNotAes256IsRefusedAtStartup()
    {
        Assert.Throws<ArgumentException>(() => new CredentialCipher(new byte[16]));
        Assert.Throws<ArgumentException>(() => CredentialCipher.FromBase64(Convert.ToBase64String(new byte[8])));
    }
}
