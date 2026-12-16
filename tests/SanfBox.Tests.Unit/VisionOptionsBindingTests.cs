using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SanfBox.Application.Ports;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The chain's rules are tested; this is the wire between a settings file and those rules. A binding that silently
/// produced an empty list would look exactly like a working default - no order, nobody disabled - so the keys are
/// spelled out here and the options are read the way both hosts read them.
/// </summary>
public sealed class VisionOptionsBindingTests
{
    private static VisionOptions Bind(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.Configure<VisionOptions>(configuration.GetSection(VisionOptions.SectionName));
        using var provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IOptions<VisionOptions>>().Value;
    }

    [Fact]
    public void TheOrderAndTheDisabledListComeFromTheSection()
    {
        var options = Bind(new Dictionary<string, string?>
        {
            ["Vision:Order:0"] = "cloudflare",
            ["Vision:Order:1"] = "gemini",
            ["Vision:Disabled:0"] = "gemini",
        });

        Assert.Equal(["cloudflare", "gemini"], options.Order);
        Assert.Equal(["gemini"], options.Disabled);
    }

    [Fact]
    public void ASettingsFileThatSaysNothingLeavesBothEmptyRatherThanInventing()
    {
        var options = Bind(new Dictionary<string, string?> { ["Vision:GeminiModel"] = "gemini-2.5-flash" });

        Assert.Empty(options.Order);
        Assert.Empty(options.Disabled);
        Assert.Equal("gemini-2.5-flash", options.GeminiModel);
    }

    [Fact]
    public void TheOrderReachesTheChainAndDecidesWhoRunsFirst()
    {
        var options = Bind(new Dictionary<string, string?>
        {
            ["Vision:Order:0"] = "cloudflare",
            ["Vision:Disabled:0"] = "gemini",
        });

        var chain = new SanfBox.Infrastructure.Vision.VisionReaderChain(
            [new Fake("gemini"), new Fake("cloudflare")],
            order: options.Order,
            disabled: options.Disabled);

        Assert.Equal("cloudflare", chain.Name);
    }

    private sealed class Fake(string name) : IProductVisionReader
    {
        public string Name => name;

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken) =>
            Task.FromResult(VisionReading.Failed(name, "not called"));
    }
}
