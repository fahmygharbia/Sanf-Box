using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SanfBox.Infrastructure.Persistence;
using SanfBox.Infrastructure.Security;

namespace SanfBox.Tests.Integration;

/// <summary>
/// The credential store against a real context: what lands in the row is ciphertext, the secret comes
/// back only when asked for by name, and everything a screen can read is masked.
/// </summary>
public sealed class ProviderCredentialStoreTests
{
    private static (EfProviderCredentialStore Store, SanfBoxDbContext Context) Build()
    {
        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>()
            .UseInMemoryDatabase("credentials-" + Guid.NewGuid().ToString("N"))
            .Options;
        var context = new SqlServerSanfBoxDbContext(options);
        var store = new EfProviderCredentialStore(
            () => new SqlServerSanfBoxDbContext(options),
            new CredentialCipher(RandomNumberGenerator.GetBytes(32)),
            TimeProvider.System);
        return (store, context);
    }

    [Fact]
    public async Task ASavedSecretComesBackAndTheRowHoldsNoPlainText()
    {
        var (store, context) = Build();
        const string secret = "AIzaSyD-store-round-trip-key";

        await store.SaveAsync("gemini", secret, TestContext.Current.CancellationToken);

        Assert.Equal(secret, await store.SecretAsync("gemini", TestContext.Current.CancellationToken));

        await using (context)
        {
            var row = await context.Credentials.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal("gemini", row.Provider);
            Assert.DoesNotContain(secret, row.CipherText, StringComparison.Ordinal);
            Assert.DoesNotContain("AIzaSyD", row.MaskedTail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task SavingAgainReplacesTheSecretAndKeepsOneRow()
    {
        var (store, context) = Build();

        await store.SaveAsync("gemini", "first-key-1234", TestContext.Current.CancellationToken);
        await store.SaveAsync("gemini", "second-key-5678", TestContext.Current.CancellationToken);

        Assert.Equal("second-key-5678", await store.SecretAsync("gemini", TestContext.Current.CancellationToken));

        await using (context)
        {
            Assert.Equal(1, await context.Credentials.CountAsync(TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task AScreenSeesOnlyTheTail()
    {
        var (store, _) = Build();

        await store.SaveAsync("cloudflare", "cloudflare-token-abcd", TestContext.Current.CancellationToken);
        var listed = await store.ListAsync(TestContext.Current.CancellationToken);

        var state = Assert.Single(listed);
        Assert.Equal("cloudflare", state.Provider);
        Assert.EndsWith("abcd", state.MaskedTail, StringComparison.Ordinal);
        Assert.DoesNotContain("cloudflare-token", state.MaskedTail, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AProviderWithNothingStoredReturnsNothingRatherThanThrowing()
    {
        var (store, _) = Build();

        Assert.Null(await store.SecretAsync("gemini", TestContext.Current.CancellationToken));
    }
}
