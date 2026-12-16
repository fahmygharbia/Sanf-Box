using Microsoft.Extensions.DependencyInjection;
using SanfBox.Api;
using SanfBox.Application.Ports;
using SanfBox.Application.Settings;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Tests.Unit;

/// <summary>
/// SP-008's two rules that cost money when they are wrong, tested where they are decided rather than where they are
/// used: the operator's local-only switch wins over every key, and a provider they switched off is never chosen even
/// when its key is present and valid. The plan is resolved before any build starts, so this is the boundary that
/// decides whether a paid call can happen at all.
/// </summary>
public sealed class PackPlanProviderTests
{
    [Fact]
    public async Task LocalOnlyWinsOverEveryKey()
    {
        var services = Provider(new AppSettings(20, false, LocalOnly: true), geminiKey: "key", cloudflareKey: "key");

        var plan = await PackPlan.ResolveAsync(services, TestContext.Current.CancellationToken);

        Assert.Equal(PackMode.Ocr, plan.Mode);
        Assert.Null(plan.Provider);
        Assert.Equal("local-only", plan.Reason);
    }

    [Fact]
    public async Task ADisabledProviderIsNeverChosenEvenWithAValidKey()
    {
        var services = Provider(
            new AppSettings(20, false, LocalOnly: false, GeminiEnabled: false, CloudflareEnabled: true),
            geminiKey: "key",
            cloudflareKey: "key");

        var plan = await PackPlan.ResolveAsync(services, TestContext.Current.CancellationToken);

        Assert.Equal("cloudflare", plan.Provider);
        // The disabled provider is carried to the reader as well, so the chain that runs and the decision that chose it
        // cannot disagree about who may be called.
        Assert.Contains("gemini", plan.Disabled);
        Assert.DoesNotContain("cloudflare", plan.Disabled);
    }

    [Fact]
    public async Task NothingEnabledMeansTheLocalReaderAndNoProviderAtAll()
    {
        var services = Provider(
            new AppSettings(20, false, LocalOnly: false, GeminiEnabled: false, CloudflareEnabled: false),
            geminiKey: "key",
            cloudflareKey: "key");

        var plan = await PackPlan.ResolveAsync(services, TestContext.Current.CancellationToken);

        Assert.Equal(PackMode.Ocr, plan.Mode);
        Assert.Null(plan.Provider);
        Assert.Equal(2, plan.Disabled.Count);
    }

    private static IServiceProvider Provider(AppSettings settings, string? geminiKey, string? cloudflareKey)
    {
        var collection = new ServiceCollection();
        collection.AddSingleton<VisionOptions>(new VisionOptions { GeminiModel = "gemini-x", CloudflareModel = "cf-x" });
        collection.AddSingleton<IAppSettingsStore>(new SettingsStore(settings));
        collection.AddSingleton<IProviderCredentialStore>(new Credentials(geminiKey, cloudflareKey));
        collection.AddSingleton<IModelCatalogue>(new Catalogue());
        return collection.BuildServiceProvider();
    }

    private sealed class SettingsStore(AppSettings settings) : IAppSettingsStore
    {
        public Task<AppSettings> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(settings);

        public Task<AppSettings> SaveAsync(AppSettings saved, CancellationToken cancellationToken) => Task.FromResult(saved);
    }

    private sealed class Credentials(string? gemini, string? cloudflare) : IProviderCredentialStore
    {
        public Task<string?> SecretAsync(string provider, CancellationToken cancellationToken) =>
            Task.FromResult(provider.Equals("gemini", StringComparison.OrdinalIgnoreCase) ? gemini : cloudflare);

        public Task SaveAsync(string provider, string secret, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<ProviderCredentialState>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ProviderCredentialState>>([]);

        public Task<string?> SelectedModelAsync(string provider, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task SaveSelectedModelAsync(string provider, string model, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class Catalogue : IModelCatalogue
    {
        public Task<IReadOnlyList<ModelChoice>> ListAsync(string provider, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ModelChoice>>([]);
    }
}
