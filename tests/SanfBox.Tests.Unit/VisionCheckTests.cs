using SanfBox.Application.Ports;
using SanfBox.Cli;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The vision check, which is the run to make before a key exists: it reads the same configuration a build reads, says
/// what the chain will do with it, and sends nothing. The live half is proved with a stub chain, because a test that
/// spends is not a test.
/// </summary>
public sealed class VisionCheckTests
{
    [Fact]
    public async Task TheCheckReportsTheConfigurationAndSendsNothing()
    {
        var chain = new StubChain(VisionReading.Failed("stub", "should not be called"));
        var output = new StringWriter();

        var exit = await VisionCheckCommand.RunAsync(new VisionOptions(), chain, output, null, TestContext.Current.CancellationToken);
        var text = output.ToString();

        Assert.Equal(0, exit);
        Assert.Contains("nothing is sent by this command", text, StringComparison.Ordinal);
        Assert.Contains("gemini", text, StringComparison.Ordinal);
        Assert.Contains("missing (api key)", text, StringComparison.Ordinal);
        Assert.Contains("missing (account id and token)", text, StringComparison.Ordinal);
        Assert.Contains("ready: nothing", text, StringComparison.Ordinal);
        Assert.Equal(0, chain.Calls);
    }

    [Fact]
    public async Task TheCheckNamesTheProviderThatIsReadyWhenItsKeyIsThere()
    {
        var chain = new StubChain(VisionReading.Failed("stub", "should not be called"));
        var output = new StringWriter();

        var options = new VisionOptions { GeminiApiKey = "not-a-real-key" };
        await VisionCheckCommand.RunAsync(options, chain, output, null, TestContext.Current.CancellationToken);
        var text = output.ToString();

        Assert.Contains("key: set", text, StringComparison.Ordinal);
        Assert.Contains("ready: gemini", text, StringComparison.Ordinal);
        Assert.DoesNotContain("not-a-real-key", text, StringComparison.Ordinal);
        Assert.Equal(0, chain.Calls);
    }

    [Fact]
    public async Task TheCheckSaysWhenAProviderIsSwitchedOffEvenWithItsKey()
    {
        var chain = new StubChain(VisionReading.Failed("stub", "should not be called"));
        var output = new StringWriter();

        var options = new VisionOptions { GeminiApiKey = "set", Disabled = ["gemini"] };
        await VisionCheckCommand.RunAsync(options, chain, output, null, TestContext.Current.CancellationToken);
        var text = output.ToString();

        Assert.Contains("switched off in configuration", text, StringComparison.Ordinal);
        Assert.Contains("ready: nothing", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLiveCheckSendsOnePictureAndPrintsWhatCameBack()
    {
        var picture = Path.Combine(Path.GetTempPath(), "sanfbox-vision-check-" + Guid.NewGuid().ToString("N") + ".png");
        await File.WriteAllBytesAsync(picture, [1, 2, 3, 4], TestContext.Current.CancellationToken);

        try
        {
            var chain = new StubChain(new VisionReading
            {
                Model = "stub-model",
                Products = [new VisionProduct { Name = "شامبو", Sku = "SKU-1", Price = 40m, Confidence = 0.9 }],
            });

            var output = new StringWriter();
            var exit = await VisionCheckCommand.RunAsync(new VisionOptions(), chain, output, picture, TestContext.Current.CancellationToken);
            var text = output.ToString();

            Assert.Equal(0, exit);
            Assert.Contains(VisionCheckCommand.SpendingNotice, text, StringComparison.Ordinal);
            Assert.Contains("read: 1 product(s) by stub-model", text, StringComparison.Ordinal);
            Assert.Contains("name='شامبو' sku='SKU-1' price=40", text, StringComparison.Ordinal);
            Assert.Equal(1, chain.Calls);
            Assert.Equal(1, chain.Images);
        }
        finally
        {
            File.Delete(picture);
        }
    }

    [Fact]
    public async Task TheLiveCheckReportsARefusalRatherThanAnEmptySuccess()
    {
        var picture = Path.Combine(Path.GetTempPath(), "sanfbox-vision-check-" + Guid.NewGuid().ToString("N") + ".png");
        await File.WriteAllBytesAsync(picture, [1, 2, 3, 4], TestContext.Current.CancellationToken);

        try
        {
            var chain = new StubChain(VisionReading.Failed("stub", "no key is configured for this provider"));
            var output = new StringWriter();

            var exit = await VisionCheckCommand.RunAsync(new VisionOptions(), chain, output, picture, TestContext.Current.CancellationToken);
            var text = output.ToString();

            Assert.Equal(1, exit);
            Assert.Contains("refused: no key is configured for this provider", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(picture);
        }
    }

    /// <summary>A chain that answers with what it was given and counts what it was asked.</summary>
    private sealed class StubChain(VisionReading reading) : IProductVisionReader
    {
        public int Calls { get; private set; }

        public int Images { get; private set; }

        public string Name => "stub";

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken)
        {
            Calls++;
            Images = images.Count;
            return Task.FromResult(reading);
        }
    }
}
