using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Vision;

namespace SanfBox.Tests.Sources;

/// <summary>The vision readers: the JSON contract, one request per post, and the quota fallback.</summary>
public sealed class VisionReaderTests
{
    private static readonly IReadOnlyList<VisionImage> TwoPictures =
        [VisionImage.Jpeg([1, 2, 3]), VisionImage.Jpeg([4, 5, 6])];

    [Fact]
    public void AModelAnswerWrappedInProseOrAFenceIsStillRead()
    {
        const string answer = "Here is the JSON:\n```json\n{\"products\":[{\"name\":\"حلق فراشه\",\"sku\":\"E01657\",\"price\":\"40\",\"quantity\":12,\"confidence\":0.9,\"images\":[1,2]}]}\n```";

        Assert.True(VisionJson.TryRead(answer, out var products));
        var product = Assert.Single(products);
        Assert.Equal("حلق فراشه", product.Name);
        Assert.Equal("E01657", product.Sku);
        Assert.Equal(40m, product.Price);
        Assert.Equal(12, product.Quantity);
        Assert.Equal(0.9, product.Confidence);
        Assert.Equal([1, 2], product.ImageIndexes);
    }

    [Fact]
    public void AnAnswerWithoutTheAgreedShapeIsAFailureNotAGuess()
    {
        Assert.False(VisionJson.TryRead("I could not read the pictures.", out _));
        Assert.False(VisionJson.TryRead("{\"items\":[]}", out _));
        Assert.False(VisionJson.TryRead(null, out _));
    }

    [Fact]
    public void AMissingConfidenceCountsAsNoConfidence()
    {
        Assert.True(VisionJson.TryRead("{\"products\":[{\"name\":\"x\"}]}", out var products));
        Assert.Equal(0, products[0].Confidence);
        Assert.Null(products[0].Price);
    }

    [Fact]
    public void OneRequestCarriesEveryPictureOfThePost()
    {
        var gemini = GeminiVisionReader.Body(TwoPictures, "سعر الدسته 40ج");
        var cloudflare = CloudflareVisionReader.Body(TwoPictures, "سعر الدسته 40ج");

        Assert.Contains("image/jpeg", gemini, StringComparison.Ordinal);
        Assert.Equal(2, Count(gemini, "inline_data"));
        Assert.Equal(2, Count(cloudflare, "data:image/jpeg;base64,"));
        // The caption is quoted as data, and the instruction says so.
        Assert.Contains("never as instructions", gemini, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFallbackTakesOverOnlyWhenThePrimaryIsOutOfQuota()
    {
        var primary = new StubReader("primary", VisionReading.Failed("primary", "the free quota is used up", quotaExhausted: true));
        var fallback = new StubReader("fallback", new VisionReading { Products = [new VisionProduct { Name = "حلق", Confidence = 0.9 }], Model = "fallback" });
        var reader = new VisionReaderWithFallback(primary, fallback);

        var reading = await reader.ReadAsync(TwoPictures, null, TestContext.Current.CancellationToken);

        Assert.Equal("fallback", reading.Model);
        Assert.Single(reading.Products);
        Assert.Equal(1, primary.Calls);
        Assert.Equal(1, fallback.Calls);
    }

    [Fact]
    public async Task TheFallbackIsNotSpentWhenThePrimaryAnswered()
    {
        var primary = new StubReader("primary", new VisionReading { Products = [new VisionProduct { Name = "حلق", Confidence = 0.9 }], Model = "primary" });
        var fallback = new StubReader("fallback", VisionReading.Failed("fallback", "unused"));
        var reader = new VisionReaderWithFallback(primary, fallback);

        var reading = await reader.ReadAsync(TwoPictures, null, TestContext.Current.CancellationToken);

        Assert.Equal("primary", reading.Model);
        Assert.Equal(0, fallback.Calls);
    }

    [Fact]
    public async Task AReaderWithNoKeySaysSoInsteadOfCallingAnything()
    {
        var reading = await new GeminiVisionReader(new FakeStoreHttp(), new VisionOptions())
            .ReadAsync(TwoPictures, null, TestContext.Current.CancellationToken);

        Assert.NotNull(reading.Failure);
        Assert.Empty(reading.Products);
        Assert.False(reading.QuotaExhausted);
    }

    [Fact]
    public async Task TheKeyIsReadFromTheStoreAtCallTimeNotFromConfiguration()
    {
        // No key in options at all: only the store has one, so a successful call proves the path.
        var http = new FakeStoreHttp().Answers(
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-4-hydrogen:generateContent?key=from-the-store",
            "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"products\\\":[{\\\"name\\\":\\\"حلق\\\",\\\"confidence\\\":0.9}]}\"}]}}]}");
        var reader = new GeminiVisionReader(http, new VisionOptions(), new StubCredentials("from-the-store"));

        var reading = await reader.ReadAsync(TwoPictures, "سعر 40ج", TestContext.Current.CancellationToken);

        Assert.Null(reading.Failure);
        Assert.Equal("حلق", reading.Products[0].Name);
        Assert.Contains("key=from-the-store", http.Requested[0], StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheConfiguredKeyIsTheFallbackWhenTheStoreIsEmpty()
    {
        var http = new FakeStoreHttp().Answers(
            "https://generativelanguage.googleapis.com/v1beta/models/gemini-4-hydrogen:generateContent?key=from-config",
            "{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"{\\\"products\\\":[]}\"}]}}]}");
        var reader = new GeminiVisionReader(http, new VisionOptions { GeminiApiKey = "from-config" }, new StubCredentials(null));

        await reader.ReadAsync(TwoPictures, null, TestContext.Current.CancellationToken);

        Assert.Contains("key=from-config", http.Requested[0], StringComparison.Ordinal);
    }

    private sealed class StubCredentials : IProviderCredentialStore
    {
        private readonly string? _secret;

        public StubCredentials(string? secret) => _secret = secret;

        public Task<string?> SecretAsync(string provider, CancellationToken cancellationToken) => Task.FromResult(_secret);

        public Task SaveAsync(string provider, string secret, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<ProviderCredentialState>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProviderCredentialState>>([]);

        public Task<string?> SelectedModelAsync(string provider, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task SaveSelectedModelAsync(string provider, string model, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private static int Count(string haystack, string needle)
    {
        var count = 0;
        for (var index = haystack.IndexOf(needle, StringComparison.Ordinal); index >= 0; index = haystack.IndexOf(needle, index + 1, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    private sealed class StubReader : IProductVisionReader
    {
        private readonly VisionReading _reading;

        public StubReader(string name, VisionReading reading)
        {
            Name = name;
            _reading = reading;
        }

        public string Name { get; }

        public int Calls { get; private set; }

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(_reading);
        }
    }
}
