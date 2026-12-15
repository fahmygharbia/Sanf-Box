using SanfBox.Application.Accounts;

namespace SanfBox.Tests.Unit;

/// <summary>
/// When a try is spent. The rule is one line, and it is the line that decides whether a person is charged
/// for a channel that gave them nothing, so it is tested rather than trusted.
/// </summary>
public sealed class TrialCounterTests
{
    [Fact]
    public void APackWithNoProductsCostsNothing() => Assert.False(TrialCounter.ShouldCharge(0, countEmptySearches: false));

    [Fact]
    public void APackWithProductsSpendsOneTry() => Assert.True(TrialCounter.ShouldCharge(1, countEmptySearches: false));

    [Fact]
    public void WithTheSwitchOnAnEmptySearchStillSpendsATry() =>
        Assert.True(TrialCounter.ShouldCharge(0, countEmptySearches: true));

    [Fact]
    public void WithTheSwitchOffAFullPackStillSpendsOne() =>
        Assert.True(TrialCounter.ShouldCharge(7, countEmptySearches: false));

    [Theory]
    [InlineData(2)]
    [InlineData(40)]
    [InlineData(5000)]
    public void AnyNumberOfProductsIsOneTry(int products) => Assert.True(TrialCounter.ShouldCharge(products, countEmptySearches: false));
}
