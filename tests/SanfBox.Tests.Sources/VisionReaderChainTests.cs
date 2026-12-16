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

    [Fact]
    public async Task ACallTheBudgetRefusesIsNeverMade()
    {
        // The ceiling is checked before the call, so a provider that is over its limit is not called at all: no request,
        // no spend, and the failure names the limit rather than pretending the provider broke.
        var budget = SanfBox.Application.Building.ProviderBudget.InMemory(
            new SanfBox.Application.Building.ProviderLimits(MaxCallsPerDay: 1, MaxConcurrentCalls: 5),
            TimeProvider.System);
        var alpha = new Fake("alpha", VisionReading.Failed("alpha", "down"));
        var beta = new Fake("beta", Answered("beta"));
        var chain = new VisionReaderChain([alpha, beta], budget: budget);

        // One call is allowed and fails; the next one for the same provider is refused by the budget.
        await chain.ReadAsync(One, null, TestContext.Current.CancellationToken);
        var second = await chain.ReadAsync(One, null, TestContext.Current.CancellationToken);

        Assert.Equal(1, alpha.Calls);
        Assert.Equal(1, beta.Calls);
        Assert.NotNull(second.Failure);
        Assert.Contains("alpha", second.Failure!, StringComparison.Ordinal);
        Assert.Equal(2, budget.Record.Count);
    }

    [Fact]
    public async Task WhenTheAllowanceCannotBeEstablishedNoPaidProviderIsCalled()
    {
        // The store throws, so the day's spending is unknown. The chain must not spend: the provider is never called and
        // the failure says why, which is what sends the build to the local reader.
        var budget = new SanfBox.Application.Building.ProviderBudget(
            new SanfBox.Application.Building.ProviderLimits(MaxCallsPerDay: 100, MaxConcurrentCalls: 5),
            TimeProvider.System,
            new BrokenStore());

        await Assert.ThrowsAsync<InvalidOperationException>(() => budget.HydrateAsync(TestContext.Current.CancellationToken));

        var alpha = new Fake("alpha", Answered("alpha"));
        var chain = new VisionReaderChain([alpha], budget: budget);
        var reading = await chain.ReadAsync(One, null, TestContext.Current.CancellationToken);

        Assert.Equal(0, alpha.Calls);
        Assert.NotNull(reading.Failure);
        Assert.Contains("alpha", reading.Failure!, StringComparison.Ordinal);
    }

    private sealed class BrokenStore : SanfBox.Application.Building.IProviderUsageStore
    {
        public Task<IReadOnlyDictionary<string, int>> CountsAsync(DateOnly day, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("no usage table");

        public Task RecordAsync(SanfBox.Application.Building.ProviderCall call, DateOnly day, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("no usage table");
    }

    private static VisionReading Answered(string model) =>
        new() { Model = model, Products = [new VisionProduct { Name = "شامبو", Confidence = 0.9 }] };

    /// <summary>
    /// The ceiling is per provider, not per model. Gemini names itself "Gemini " + the selected model, so keying the
    /// budget on the name let a model change inside the same day hand out a fresh allowance - the limit in the plan is
    /// per provider. Two readers of one provider with different models share one day's allowance.
    /// </summary>
    [Fact]
    public async Task ChangingTheModelDoesNotBuyAFreshDaysAllowance()
    {
        var budget = SanfBox.Application.Building.ProviderBudget.InMemory(
            new SanfBox.Application.Building.ProviderLimits(MaxCallsPerDay: 1, MaxConcurrentCalls: 5),
            TimeProvider.System);

        var flash = new Fake("Gemini gemini-2.5-flash", Answered("gemini-2.5-flash"), provider: "gemini");
        var pro = new Fake("Gemini gemini-2.5-pro", Answered("gemini-2.5-pro"), provider: "gemini");

        // The same installation, two days apart in nothing but the model the operator picked.
        var onFlash = new VisionReaderChain([flash], budget: budget);
        var onPro = new VisionReaderChain([pro], budget: budget);

        var first = await onFlash.ReadAsync(One, null, TestContext.Current.CancellationToken);
        Assert.Null(first.Failure);
        Assert.Equal(1, flash.Calls);

        var second = await onPro.ReadAsync(One, null, TestContext.Current.CancellationToken);

        Assert.Equal(0, pro.Calls);
        Assert.NotNull(second.Failure);
        Assert.Contains("gemini", second.Failure!, StringComparison.Ordinal);
    }

    /// <summary>A provider name that differs from the reader's name is the whole point of this fake.</summary>
    private sealed class Fake(string name, VisionReading reading, string? provider = null) : IProductVisionReader
    {
        public string Name => name;

        public string Provider => provider ?? name;

        public int Calls { get; private set; }

        public Task<VisionReading> ReadAsync(IReadOnlyList<VisionImage> images, string? postText, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(reading);
        }
    }
}
