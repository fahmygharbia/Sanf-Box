using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The wire between a configuration file and the refresh rules. A section that failed to bind would look exactly like a
/// working default, so the keys are spelled out here and read the way the host reads them.
/// </summary>
public sealed class RefreshOptionsBindingTests
{
    private static RefreshOptions Bind(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.Configure<RefreshOptions>(configuration.GetSection(RefreshOptions.SectionName));
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<RefreshOptions>>().Value;
    }

    [Fact]
    public void TheNumbersComeFromTheRefreshSection()
    {
        var options = Bind(new Dictionary<string, string?>
        {
            ["Refresh:MinimumAgeMinutes"] = "45",
            ["Refresh:MaxRefreshesPerRun"] = "3",
            ["Refresh:MaxRefreshesPerDay"] = "9",
            ["Refresh:FreshForMinutes"] = "120",
            ["Refresh:StaleForMinutes"] = "600",
        });

        var settings = options.ToSettings();

        Assert.Equal(TimeSpan.FromMinutes(45), settings.Policy.MinimumAge);
        Assert.Equal(3, settings.Policy.MaxRefreshesPerRun);
        Assert.Equal(9, settings.Policy.MaxRefreshesPerDay);
        Assert.Equal(TimeSpan.FromMinutes(120), settings.Freshness.FreshFor);
        Assert.Equal(TimeSpan.FromMinutes(600), settings.Freshness.StaleFor);
    }

    [Fact]
    public void ASettingsFileThatSaysNothingGivesTheDocumentedDefaults()
    {
        var settings = Bind([]).ToSettings();

        Assert.Equal(RefreshSettings.Default.Policy.MinimumAge, settings.Policy.MinimumAge);
        Assert.Equal(RefreshSettings.Default.Policy.MaxRefreshesPerRun, settings.Policy.MaxRefreshesPerRun);
        Assert.Equal(RefreshSettings.Default.Policy.MaxRefreshesPerDay, settings.Policy.MaxRefreshesPerDay);
        Assert.Equal(RefreshSettings.Default.Freshness.FreshFor, settings.Freshness.FreshFor);
        Assert.Equal(RefreshSettings.Default.Freshness.StaleFor, settings.Freshness.StaleFor);
    }

    [Fact]
    public void AMistypedNumberIsCorrectedRatherThanTurningOffRefresh()
    {
        var settings = Bind(new Dictionary<string, string?>
        {
            ["Refresh:MaxRefreshesPerRun"] = "0",
            ["Refresh:MaxRefreshesPerDay"] = "-5",
        }).ToSettings();

        Assert.Equal(1, settings.Policy.MaxRefreshesPerRun);
        Assert.Equal(1, settings.Policy.MaxRefreshesPerDay);
    }
}
