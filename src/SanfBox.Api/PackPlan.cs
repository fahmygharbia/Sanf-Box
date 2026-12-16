using SanfBox.Application.Building;
using SanfBox.Application.Configuration;
using SanfBox.Application.Ports;
using SanfBox.Application.Settings;
using SanfBox.Domain.Catalogue;
using SanfBox.Infrastructure.Images;
using SanfBox.Infrastructure.Telegram;
using SanfBox.Infrastructure.Vision;

namespace SanfBox.Api;

/// <summary>Which path a build takes, and the model it takes it with.</summary>
public sealed record PackPlanDecision(PackMode Mode, string? Provider, string? Model)
{
    /// <summary>Why the local reader was chosen, when it was: the screen says this instead of guessing.</summary>
    public string? Reason { get; init; }

    /// <summary>
    /// The providers the operator switched off, carried from the decision to the reader so the chain that runs and the
    /// chain that was decided cannot disagree about who may be called.
    /// </summary>
    public IReadOnlyList<string> Disabled { get; init; } = [];
}

/// <summary>
/// Resolves the path from the model he picked, once, before a build starts. The pick decides: a model
/// that reads pictures means the vision path with that model, a model that does not means the local OCR
/// path. With no database, no key or no pick, the answer is OCR - the screen can then say so before the
/// button is pressed instead of leaving the person to guess what a build will cost.
/// </summary>
public static class PackPlan
{
    public static async Task<PackPlanDecision> ResolveAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);

        var configured = services.GetRequiredService<VisionOptions>();
        var credentials = services.GetService<IProviderCredentialStore>();
        var catalogue = services.GetRequiredService<IModelCatalogue>();

        // His switches come first: the explicit local-only choice wins over every key, and a provider he
        // switched off is never called even when its key is present and valid.
        var settings = services.GetService<IAppSettingsStore>() is { } store
            ? await store.ReadAsync(cancellationToken).ConfigureAwait(false)
            : AppSettings.Default;
        var disabled = SecretCatalog.ProviderNames
            .Where(provider => !settings.ProviderEnabled(provider))
            .ToList();

        if (settings.LocalOnly)
        {
            return new PackPlanDecision(PackMode.Ocr, null, null) { Reason = "local-only", Disabled = disabled };
        }

        // A key may be in the database or in configuration; either one is enough to take the vision path.
        // The first provider with a key decides: Gemini is primary, Cloudflare is the fallback.
        var anyEnabled = false;
        var anyKey = false;
        foreach (var provider in SecretCatalog.ProviderNames)
        {
            if (!settings.ProviderEnabled(provider))
            {
                continue;
            }

            anyEnabled = true;

            var stored = credentials is null
                ? null
                : await credentials.SecretAsync(provider, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(stored) && !HasConfiguredKey(configured, provider))
            {
                continue;
            }

            anyKey = true;

            var selected = credentials is null
                ? null
                : await credentials.SelectedModelAsync(provider, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(selected))
            {
                // A key with no pick still reads pictures: the model configured for that provider is the
                // one it uses, so a key on its own is never dead weight.
                return new PackPlanDecision(PackMode.Vision, provider, ConfiguredModel(configured, provider)) { Disabled = disabled };
            }

            var models = await catalogue.ListAsync(provider, cancellationToken).ConfigureAwait(false);
            var choice = models.FirstOrDefault(model => string.Equals(model.Id, selected, StringComparison.OrdinalIgnoreCase));
            return choice is { SupportsVision: true }
                ? new PackPlanDecision(PackMode.Vision, provider, choice.Id)
                : new PackPlanDecision(PackMode.Ocr, provider, choice?.Id ?? selected) { Reason = "model-not-vision", Disabled = disabled };
        }

        return new PackPlanDecision(PackMode.Ocr, null, null)
        {
            Reason = anyEnabled ? (anyKey ? "model-not-picked" : "no-key") : "provider-off",
            Disabled = disabled,
        };
    }

    /// <summary>Whether configuration carries a usable key for this provider.</summary>
    private static bool HasConfiguredKey(VisionOptions configured, string provider) =>
        string.Equals(provider, "gemini", StringComparison.OrdinalIgnoreCase)
            ? !string.IsNullOrWhiteSpace(configured.GeminiApiKey)
            : !string.IsNullOrWhiteSpace(configured.CloudflareAccountId)
              && !string.IsNullOrWhiteSpace(configured.CloudflareApiToken);

    /// <summary>The model configuration names for this provider, used when nothing was picked.</summary>
    private static string ConfiguredModel(VisionOptions configured, string provider) =>
        string.Equals(provider, "cloudflare", StringComparison.OrdinalIgnoreCase)
            ? configured.CloudflareModel
            : configured.GeminiModel;

    /// <summary>The provider that is not the chosen one, so the chain still has an explicit second reader.</summary>
    private static string Other(string provider) =>
        string.Equals(provider, "gemini", StringComparison.OrdinalIgnoreCase) ? "cloudflare" : "gemini";

    /// <summary>The channel handler for a vision build: the same OCR reader, plus the model that was picked.</summary>
    public static BuildSanfBoxHandler VisionHandler(IServiceProvider services, PackPlanDecision plan)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(plan);

        var configured = services.GetRequiredService<VisionOptions>();
        var options = new VisionOptions
        {
            GeminiApiKey = configured.GeminiApiKey,
            GeminiModel = string.Equals(plan.Provider, "gemini", StringComparison.OrdinalIgnoreCase) && plan.Model is { } gemini
                ? gemini
                : configured.GeminiModel,
            CloudflareAccountId = configured.CloudflareAccountId,
            CloudflareApiToken = configured.CloudflareApiToken,
            CloudflareModel = string.Equals(plan.Provider, "cloudflare", StringComparison.OrdinalIgnoreCase) && plan.Model is { } cloudflare
                ? cloudflare
                : configured.CloudflareModel,
            ReviewFloor = configured.ReviewFloor,
            MaxPicturesPerRequest = configured.MaxPicturesPerRequest,
        };

        var http = services.GetRequiredService<IStoreHttp>();
        var credentials = services.GetService<IProviderCredentialStore>();
        // The provider the plan chose runs first, the other one follows only if the first cannot answer, and any
        // provider the operator switched off is not in the chain at all. One reader, one order, decided in one place.
        var reader = new VisionReaderChain(
            [
                new GeminiVisionReader(http, options, credentials),
                new CloudflareVisionReader(http, options, credentials),
            ],
            order: plan.Provider is { } chosen ? [chosen, Other(chosen)] : null,
            disabled: plan.Disabled,
            budget: services.GetService<SanfBox.Application.Building.ProviderBudget>());

        return new BuildSanfBoxHandler(
            services.GetRequiredService<IChannelSource>(),
            services.GetRequiredService<IImageFetcher>(),
            services.GetRequiredService<IProductImageReader>(),
            services.GetRequiredService<TimeProvider>(),
            new VisionPackBuilder(reader, services.GetRequiredService<IImageFetcher>(), options));
    }
}
