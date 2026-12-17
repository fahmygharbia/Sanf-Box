using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Vision;

namespace SanfBox.Tests.Sources;

/// <summary>
/// A model id is the one part of the product that goes stale without any code changing, so the rule is that this build calls
/// only ids it can confirm, and refuses the rest at the point of the call. These tests hold the catalogue to that rule.
/// </summary>
public sealed class ModelConfirmationTests
{
    [Fact]
    public void EveryIdTheScreenOffersIsOneThisBuildCanCall()
    {
        Assert.All(ProviderModelCatalogue.GeminiDocumented, choice => Assert.True(
            ModelConfirmation.IsConfirmed("gemini", choice.Id),
            choice.Id + " is offered by the screen but is not a confirmed id"));

        Assert.All(ProviderModelCatalogue.CloudflareDocumented, choice => Assert.True(
            ModelConfirmation.IsConfirmed("cloudflare", choice.Id),
            choice.Id + " is offered by the screen but is not a confirmed id"));
    }

    /// <summary>The ids the catalogue used to name are retired: offering them would offer calls that cannot work.</summary>
    [Theory]
    [InlineData("gemini-2.5-flash")]
    [InlineData("gemini-2.5-pro")]
    [InlineData("gemini-2.5-flash-lite")]
    [InlineData("gemini-2.0-flash")]
    [InlineData("text-embedding-004")]
    public void TheRetiredIdsAreNotConfirmedAndNotOffered(string retired)
    {
        Assert.False(ModelConfirmation.IsConfirmed("gemini", retired));
        Assert.DoesNotContain(ProviderModelCatalogue.GeminiDocumented, choice => choice.Id == retired);
    }

    [Fact]
    public void TheConfirmationCarriesTheDayItWasCheckedAndWhere()
    {
        Assert.Equal(new DateOnly(2026, 12, 17), ModelConfirmation.CheckedOn);
        Assert.Contains("ai.google.dev", ModelConfirmation.Sources["gemini"], StringComparison.Ordinal);
        Assert.Contains("cloudflare.com", ModelConfirmation.Sources["cloudflare"], StringComparison.Ordinal);
    }

    /// <summary>
    /// The refusal has to happen before the call. This is the reader being handed an id nobody confirmed, with no key and no
    /// network: the answer must be that the id is unconfirmed, not that a key is missing.
    /// </summary>
    [Fact]
    public async Task AReaderHandedAnUnconfirmedIdRefusesBeforeItCalls()
    {
        var options = new VisionOptions { GeminiApiKey = "not-a-real-key", GeminiModel = "gemini-2.5-flash" };
        var reader = new GeminiVisionReader(new FakeStoreHttp(), options);

        var reading = await reader.ReadAsync([], null, TestContext.Current.CancellationToken);

        Assert.Empty(reading.Products);
        Assert.Contains("not one this build can confirm", reading.Failure ?? string.Empty, StringComparison.Ordinal);
    }
}
