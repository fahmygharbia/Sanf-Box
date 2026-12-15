using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Vision;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The model list is what the provider offers, never what someone remembered. These tests hold the two
/// halves of that: the live answer is read as it arrives, and when there is no answer the documented
/// list is used and every entry says it is the documented one.
/// </summary>
public sealed class ProviderModelCatalogueTests
{
    [Fact]
    public void ReadsWhatGoogleSaysTheKeyCanUse()
    {
        const string Body = """
            {"models":[
              {"name":"models/gemini-2.5-flash","displayName":"Gemini 2.5 Flash","supportedGenerationMethods":["generateContent","countTokens"]},
              {"name":"models/text-embedding-004","displayName":"Text Embedding 004","supportedGenerationMethods":["embedContent"]}
            ]}
            """;

        var models = ProviderModelCatalogue.ParseGemini(Body);

        var flash = Assert.Single(models);
        Assert.Equal("gemini-2.5-flash", flash.Id);
        Assert.Equal("Gemini 2.5 Flash", flash.Label);
        Assert.True(flash.SupportsVision);
        Assert.Equal(ModelListSource.Live, flash.Source);
    }

    [Fact]
    public void AModelThatCannotGenerateContentIsNotOffered() =>
        Assert.Empty(ProviderModelCatalogue.ParseGemini("""{"models":[{"name":"models/text-embedding-004","supportedGenerationMethods":["embedContent"]}]}"""));

    [Fact]
    public void AnAnswerThatIsNotTheAgreedShapeIsNotAModelList()
    {
        Assert.Empty(ProviderModelCatalogue.ParseGemini("<html>500</html>"));
        Assert.Empty(ProviderModelCatalogue.ParseGemini(null));
    }

    [Fact]
    public async Task WithoutAKeyTheDocumentedListIsUsedAndSaysSo()
    {
        var catalogue = new ProviderModelCatalogue(new NeverAsked(), new VisionOptions());

        var models = await catalogue.ListAsync("gemini", CancellationToken.None);

        Assert.NotEmpty(models);
        Assert.All(models, model => Assert.Equal(ModelListSource.Documented, model.Source));
    }

    [Fact]
    public async Task CloudflareSaysPlainlyThatItsListIsTheDocumentedOne()
    {
        var catalogue = new ProviderModelCatalogue(new NeverAsked(), new VisionOptions());

        var models = await catalogue.ListAsync("cloudflare", CancellationToken.None);

        Assert.NotEmpty(models);
        Assert.All(models, model => Assert.Equal(ModelListSource.Documented, model.Source));
        Assert.Contains(models, model => model.SupportsVision);
    }

    [Fact]
    public async Task AnUnknownProviderOffersNothing()
    {
        var catalogue = new ProviderModelCatalogue(new NeverAsked(), new VisionOptions());

        Assert.Empty(await catalogue.ListAsync("openai", CancellationToken.None));
    }

    /// <summary>Any call here is a test asking the wrong question: the list must come from the provider.</summary>
    private sealed class NeverAsked : IStoreHttp
    {
        public Task<StoreResponse?> GetAsync(string url, IReadOnlyDictionary<string, string>? headers, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No provider should be reached without a stored key.");

        public Task<StoreResponse?> PostAsync(string url, IReadOnlyDictionary<string, string>? headers, string json, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("No provider should be reached without a stored key.");
    }
}
