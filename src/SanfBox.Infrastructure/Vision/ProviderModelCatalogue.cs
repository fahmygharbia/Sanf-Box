using System.Text.Json;
using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Vision;

/// <summary>
/// The model list for the admin screen. Gemini is asked live with the key that is stored, because its
/// ListModels endpoint answers with what the key can actually use. Cloudflare's catalogue endpoint is
/// not fetched yet, so its list is the models its documentation names and every entry says so - the
/// screen prints which list it is showing rather than passing one off as the other.
/// </summary>
public sealed class ProviderModelCatalogue : IModelCatalogue
{
    private const string GeminiModelsEndpoint = "https://generativelanguage.googleapis.com/v1beta/models";

    private readonly IStoreHttp _http;
    private readonly IProviderCredentialStore? _credentials;
    private readonly VisionOptions _options;

    public ProviderModelCatalogue(IStoreHttp http, VisionOptions options, IProviderCredentialStore? credentials = null)
    {
        _http = http;
        _options = options;
        _credentials = credentials;
    }

    /// <summary>
    /// What Google's documentation names as current, used only when the live list cannot be read. Every id here is one
    /// <see cref="ModelConfirmation"/> carries a date for: the 2.5 and 2.0 ids this list used to name are deprecated or shut
    /// down, and a screen offering them would be offering calls that cannot work.
    /// </summary>
    public static IReadOnlyList<ModelChoice> GeminiDocumented { get; } =
    [
        new("gemini-4-carbon", "Gemini 4 Carbon", SupportsVision: true, ModelListSource.Documented),
        new("gemini-4-neon", "Gemini 4 Neon", SupportsVision: true, ModelListSource.Documented),
        new("gemini-4-hydrogen", "Gemini 4 Hydrogen", SupportsVision: true, ModelListSource.Documented),
        new("gemini-embedding-001", "Gemini Embedding 001", SupportsVision: false, ModelListSource.Documented),
    ];

    /// <summary>What Cloudflare's Workers AI documentation names today, until its catalogue is fetched.</summary>
    public static IReadOnlyList<ModelChoice> CloudflareDocumented { get; } =
    [
        new("@cf/meta/llama-4-scout-17b-16e-instruct", "Llama 4 Scout 17B (vision)", SupportsVision: true, ModelListSource.Documented),
        new("@cf/meta/llama-3.2-11b-vision-instruct", "Llama 3.2 11B (vision)", SupportsVision: true, ModelListSource.Documented),
        new("@cf/meta/llama-3.1-8b-instruct", "Llama 3.1 8B", SupportsVision: false, ModelListSource.Documented),
    ];

    public async Task<IReadOnlyList<ModelChoice>> ListAsync(string provider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        if (string.Equals(provider, "gemini", StringComparison.OrdinalIgnoreCase))
        {
            // Only ids this build can confirm are offered: a live list that names something retired is still a list of
            // models that cannot be called.
            var live = await GeminiAsync(cancellationToken).ConfigureAwait(false);
            var offered = live.Count > 0 ? live : GeminiDocumented;

            return [.. offered.Where(choice => ModelConfirmation.IsConfirmed("gemini", choice.Id))];
        }

        if (string.Equals(provider, "cloudflare", StringComparison.OrdinalIgnoreCase))
        {
            return [.. CloudflareDocumented.Where(choice => ModelConfirmation.IsConfirmed("cloudflare", choice.Id))];
        }

        return [];
    }

    private async Task<IReadOnlyList<ModelChoice>> GeminiAsync(CancellationToken cancellationToken)
    {
        var key = (_credentials is null ? null : await _credentials.SecretAsync("gemini", cancellationToken).ConfigureAwait(false))
            ?? _options.GeminiApiKey;

        if (string.IsNullOrWhiteSpace(key))
        {
            return [];
        }

        var response = await _http
            .GetAsync(GeminiModelsEndpoint + "?key=" + Uri.EscapeDataString(key), null, cancellationToken)
            .ConfigureAwait(false);

        return response is { IsSuccess: true } ? ParseGemini(response.Body) : [];
    }

    /// <summary>Reads Google's ListModels answer. A model that cannot generate content cannot read a post.</summary>
    public static IReadOnlyList<ModelChoice> ParseGemini(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            if (!document.RootElement.TryGetProperty("models", out var models) || models.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var choices = new List<ModelChoice>();
            foreach (var model in models.EnumerateArray())
            {
                var name = model.TryGetProperty("name", out var nameValue) ? nameValue.GetString() : null;
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var id = name.StartsWith("models/", StringComparison.Ordinal) ? name["models/".Length..] : name;
                var label = model.TryGetProperty("displayName", out var labelValue) ? labelValue.GetString() : null;
                var canGenerate = false;
                if (model.TryGetProperty("supportedGenerationMethods", out var methods) && methods.ValueKind == JsonValueKind.Array)
                {
                    canGenerate = methods.EnumerateArray().Any(method => method.GetString() == "generateContent");
                }

                if (!canGenerate)
                {
                    continue;
                }

                choices.Add(new ModelChoice(
                    id,
                    string.IsNullOrWhiteSpace(label) ? id : label,
                    SupportsVision: ReadsPictures(id),
                    ModelListSource.Live));
            }

            return choices;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// Google's list does not state a model's modalities, only what it can be asked to do, so the ones
    /// that are not picture models are named out. Everything else Gemini generates with reads pictures.
    /// </summary>
    private static bool ReadsPictures(string id) =>
        !id.Contains("embedding", StringComparison.OrdinalIgnoreCase)
        && !id.Contains("aqa", StringComparison.OrdinalIgnoreCase)
        && !id.Contains("imagen", StringComparison.OrdinalIgnoreCase)
        && !id.Contains("tts", StringComparison.OrdinalIgnoreCase)
        && !id.Contains("veo", StringComparison.OrdinalIgnoreCase);
}
