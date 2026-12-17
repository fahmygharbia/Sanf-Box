using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Vision;

namespace SanfBox.Tests.Sources;

/// <summary>
/// A model id is the one part of the product that goes stale without any code changing, so this build keeps three states
/// rather than two: current ids it may offer, legacy ids a provider still serves (a configuration already pointing at one keeps
/// working, but the screen never offers it), and retired ids that are refused outright.
/// </summary>
public sealed class ModelConfirmationTests
{
    /// <summary>Every id the screen offers is one this build may offer, on both providers.</summary>
    [Fact]
    public void EveryIdTheScreenOffersIsCurrent()
    {
        Assert.All(ProviderModelCatalogue.GeminiDocumented, choice => Assert.True(
            ModelConfirmation.IsOffered("gemini", choice.Id),
            choice.Id + " is offered by the screen but is not a current id"));

        Assert.All(ProviderModelCatalogue.CloudflareDocumented, choice => Assert.True(
            ModelConfirmation.IsOffered("cloudflare", choice.Id),
            choice.Id + " is offered by the screen but is not a current id"));
    }

    /// <summary>
    /// The legacy case, which is the one that matters for an install that already works: a configuration pointing at
    /// gemini-2.5-flash-lite keeps running, and the catalogue does not offer it to a new one.
    /// </summary>
    [Fact]
    public void ALegacyIdIsStillUsableAndIsNotOffered()
    {
        Assert.Equal(ModelStanding.Legacy, ModelConfirmation.Standing("gemini", "gemini-2.5-flash-lite"));
        Assert.True(ModelConfirmation.IsUsable("gemini", "gemini-2.5-flash-lite"));
        Assert.False(ModelConfirmation.IsOffered("gemini", "gemini-2.5-flash-lite"));
        Assert.DoesNotContain(ProviderModelCatalogue.GeminiDocumented, choice => choice.Id == "gemini-2.5-flash-lite");

        // The reason and the day travel with it, so nobody has to guess why it is allowed but not offered.
        var reason = ModelConfirmation.Legacy["gemini-2.5-flash-lite"];
        Assert.Contains("still served", reason, StringComparison.Ordinal);
        Assert.Contains("2026-12-17", reason, StringComparison.Ordinal);
    }

    /// <summary>A configuration on a legacy id is called, not refused: the reader only refuses retired and unknown ids.</summary>
    [Fact]
    public async Task AReaderOnALegacyIdCallsItRatherThanRefusing()
    {
        var http = new FakeStoreHttp()
            .Answers(
                "https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash-lite:generateContent?key=not-a-real-key",
                "{\"candidates\":[]}");

        var reader = new GeminiVisionReader(http, new VisionOptions { GeminiApiKey = "not-a-real-key", GeminiModel = "gemini-2.5-flash-lite" });

        await reader.ReadAsync([], null, TestContext.Current.CancellationToken);

        Assert.Contains(http.Requested, url => url.Contains("gemini-2.5-flash-lite", StringComparison.Ordinal));
    }

    /// <summary>The ids that are past their shutdown date are refused and never offered.</summary>
    [Theory]
    [InlineData("gemini-2.5-flash")]
    [InlineData("gemini-2.5-pro")]
    [InlineData("gemini-2.0-flash")]
    [InlineData("text-embedding-004")]
    public void ARetiredIdIsRefusedAndNotOffered(string retired)
    {
        Assert.Equal(ModelStanding.Retired, ModelConfirmation.Standing("gemini", retired));
        Assert.False(ModelConfirmation.IsUsable("gemini", retired));
        Assert.DoesNotContain(ProviderModelCatalogue.GeminiDocumented, choice => choice.Id == retired);
    }

    [Fact]
    public void AnIdNobodyCheckedIsUnknownAndNotUsable()
    {
        Assert.Equal(ModelStanding.Unknown, ModelConfirmation.Standing("gemini", "gemini-9-imaginary"));
        Assert.False(ModelConfirmation.IsUsable("gemini", "gemini-9-imaginary"));
    }

    [Fact]
    public void TheConfirmationCarriesTheDayItWasCheckedAndWhere()
    {
        Assert.Equal(new DateOnly(2026, 12, 17), ModelConfirmation.CheckedOn);
        Assert.Contains("ai.google.dev", ModelConfirmation.Sources["gemini"], StringComparison.Ordinal);
        Assert.Contains("cloudflare.com", ModelConfirmation.Sources["cloudflare"], StringComparison.Ordinal);
    }

    /// <summary>The refusal happens before the call: an unconfirmed id with a key and no network is refused for the id.</summary>
    [Fact]
    public async Task AReaderHandedARetiredIdRefusesBeforeItCalls()
    {
        var http = new FakeStoreHttp();
        var reader = new GeminiVisionReader(http, new VisionOptions { GeminiApiKey = "not-a-real-key", GeminiModel = "gemini-2.0-flash" });

        var reading = await reader.ReadAsync([], null, TestContext.Current.CancellationToken);

        Assert.Empty(reading.Products);
        Assert.Contains("retired or unknown", reading.Failure ?? string.Empty, StringComparison.Ordinal);
        Assert.Empty(http.Requested);
    }
}
