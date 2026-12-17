using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Vision;

namespace SanfBox.Tests.Sources;

/// <summary>
/// SP-008 asks for a key that can be rotated safely without a rebuild. The reader resolves the key at the moment of the
/// call rather than at construction, so this is a test of that promise rather than of a comment: the second request
/// carries the key that was saved after the first, with no restart and no new reader.
/// </summary>
public sealed class ProviderKeyRotationTests
{
    private static readonly VisionImage[] One = [VisionImage.Jpeg([1, 2, 3])];

    [Fact]
    public async Task AKeySavedBetweenTwoCallsIsTheKeyTheSecondCallUses()
    {
        var http = new FakeStoreHttp();
        var store = new RotatingCredentials("key-A", "key-B");
        var reader = new GeminiVisionReader(http, new VisionOptions { GeminiModel = "gemini-4-hydrogen" }, store);

        await reader.ReadAsync(One, "شامبو", TestContext.Current.CancellationToken);
        await reader.ReadAsync(One, "شامبو", TestContext.Current.CancellationToken);

        Assert.Equal(2, http.Requested.Count);
        Assert.Contains("key=key-A", http.Requested[0], StringComparison.Ordinal);
        Assert.Contains("key=key-B", http.Requested[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task AKeyThatIsRemovedStopsTheCallInsteadOfUsingTheOldOne()
    {
        var http = new FakeStoreHttp();
        var store = new RotatingCredentials("key-A", null);
        var reader = new GeminiVisionReader(http, new VisionOptions { GeminiModel = "gemini-4-hydrogen" }, store);

        await reader.ReadAsync(One, "شامبو", TestContext.Current.CancellationToken);
        var second = await reader.ReadAsync(One, "شامبو", TestContext.Current.CancellationToken);

        // No key means no request: a revoked key must not keep working from something cached at construction.
        Assert.Single(http.Requested);
        Assert.NotNull(second.Failure);
        Assert.Contains("no Gemini key", second.Failure!, StringComparison.Ordinal);
    }

    private sealed class RotatingCredentials(params string?[] keys) : IProviderCredentialStore
    {
        private int _reads;

        public Task<string?> SecretAsync(string provider, CancellationToken cancellationToken) =>
            Task.FromResult(_reads < keys.Length ? keys[_reads++] : keys[^1]);

        public Task SaveAsync(string provider, string secret, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<ProviderCredentialState>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProviderCredentialState>>([]);

        public Task<string?> SelectedModelAsync(string provider, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task SaveSelectedModelAsync(string provider, string model, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
