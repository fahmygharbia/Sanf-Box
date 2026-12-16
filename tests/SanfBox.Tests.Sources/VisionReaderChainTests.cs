using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Vision;

namespace SanfBox.Tests.Sources;

/// <summary>
/// SP-008's first rule, and the one that costs money when it is wrong: the providers run in the order the operator
/// chose, a disabled provider is never invoked - not as a primary and not as a fallback - and a chain with nothing
/// enabled fails as a chain so the caller reads the posts locally instead of reaching for something paid.
/// </summary>
public sealed class VisionReaderChainTests
{
    private static readonly VisionImage[] One = [VisionImage.Jpeg([1, 2, 3])];

    [Fact]
    public async Task TheOrderTheOperatorChoseIsTheOrderThatRuns()
    {
        var first = new Fake("alpha", VisionReading.Failed("alpha", "down"));
        var second = new Fake("beta", Answered("beta"));
        var chain = new VisionReaderChain([first, second], order: ["beta", "alpha"]);

        var reading = await chain.ReadAsync(One, null, TestContext.Current.CancellationToken);

        Assert.Equal("beta", reading.Model);
        Assert.Equal(["beta", "alpha"], chain.Name.Split(" then "));
        Assert.Equal(0, first.Calls);
    }

    [Fact]
    public async Task ADisabledProviderIsNeverInvokedEvenAsTheFallback()
    {
        var alpha = new Fake("alpha", VisionReading.Failed("alpha", "down"));
        var beta = new Fake("beta", Answered("beta"));
        var chain = new VisionReaderChain([alpha, beta], disabled: ["alpha"]);

        var reading = await chain.ReadAsync(One, null, TestContext.Current.CancellationToken);

        Assert.Equal("beta", reading.Model);
        Assert.Equal(0, alpha.Calls);
    }

    [Fact]
    public async Task NothingEnabledIsAChainThatSaysSoRatherThanOneThatReachesOut()
    {
        var alpha = new Fake("alpha", Answered("alpha"));
        var chain = new VisionReaderChain([alpha], disabled: ["alpha"]);

        var reading = await chain.ReadAsync(One, null, TestContext.Current.CancellationToken);

        Assert.True(chain.IsEmpty);
        Assert.Equal(0, alpha.Calls);
        Assert.NotNull(reading.Failure);
        Assert.Contains("no vision provider is enabled", reading.Failure!, StringComparison.Ordinal);
        // Not a quota failure: the caller's answer is the local reader, not a retry against something else.
        Assert.False(reading.QuotaExhausted);
    }

    [Fact]
    public async Task AFailedPrimaryHandsOverToTheNextProvider()
    {
        var alpha = new Fake("alpha", VisionReading.Failed("alpha", "not json"));
        var beta = new Fake("beta", Answered("beta"));
        var chain = new VisionReaderChain([alpha, beta]);

        var reading = await chain.ReadAsync(One, null, TestContext.Current.CancellationToken);

        Assert.Equal("beta", reading.Model);
        Assert.Equal(1, alpha.Calls);
        Assert.Equal(1, beta.Calls);
    }

    [Fact]
    public async Task EveryProviderFailingSaysWhichFailedAndWhy()
    {
        var alpha = new Fake("alpha", VisionReading.Failed("alpha", "not json", quotaExhausted: true));
        var beta = new Fake("beta", VisionReading.Failed("beta", "busy", quotaExhausted: true));
        var chain = new VisionReaderChain([alpha, beta]);

        var reading = await chain.ReadAsync(One, null, TestContext.Current.CancellationToken);

        Assert.NotNull(reading.Failure);
        Assert.Contains("alpha: not json", reading.Failure!, StringComparison.Ordinal);
        Assert.Contains("beta: busy", reading.Failure!, StringComparison.Ordinal);
        Assert.True(reading.QuotaExhausted);
    }

    [Fact]
    public async Task AnOrderThatNamesAProviderWeDoNotHaveDoesNotDropTheOthers()
    {
        var alpha = new Fake("alpha", Answered("alpha"));
        var chain = new VisionReaderChain([alpha], order: ["gamma"]);

        var reading = await chain.ReadAsync(One, null, TestContext.Current.CancellationToken);

        // The name nobody has is ignored; the provider that exists still runs rather than vanishing because a config
        // line mentioned something else first.
        Assert.Equal("alpha", reading.Model);
        Assert.Equal(1, alpha.Calls);
    }

    private static VisionReading Answered(string model) =>
        new() { Model = model, Products = [new VisionProduct { Name = "شامبو", Confidence = 0.9 }] };

    private sealed class Fake(string name, VisionReading reading) : IProductVisionReader
    {
        public string Name => name;

        public int Calls { get; private set; }

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(reading);
        }
    }
}
