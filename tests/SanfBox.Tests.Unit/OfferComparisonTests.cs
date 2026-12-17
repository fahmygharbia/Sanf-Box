using SanfBox.Application.Catalogue;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A comparison's selection is decided in one place, before anything is read: two rows is the fewest that compares, four is
/// where the columns stop being readable, blanks are not rows, and a row picked twice is one column rather than two.
/// </summary>
public sealed class OfferComparisonTests
{
    [Fact]
    public void TheSelectionIsTrimmedDedupedAndKeptInTheOrderPicked()
    {
        var comparison = new OfferComparison { OfferIds = [" offer-2 ", "offer-1", "offer-2", "", "   "] };

        Assert.Equal(["offer-2", "offer-1"], comparison.Selection);
        Assert.Equal(2, comparison.Count);
        Assert.False(comparison.TooFew);
        Assert.False(comparison.TooMany);
    }

    [Fact]
    public void OneRowIsNotAComparisonAndTheBoundIsTheScreenS()
    {
        Assert.True(new OfferComparison { OfferIds = ["offer-1"] }.TooFew);

        // The same row twice is one row: it must not pass the minimum by being counted twice.
        Assert.True(new OfferComparison { OfferIds = ["offer-1", "offer-1"] }.TooFew);

        Assert.False(new OfferComparison { OfferIds = ["1", "2", "3", "4"] }.TooMany);
        Assert.True(new OfferComparison { OfferIds = ["1", "2", "3", "4", "5"] }.TooMany);
    }

    [Fact]
    public void AnEmptySelectionIsTooFewRatherThanAnError()
    {
        var comparison = new OfferComparison();

        Assert.Empty(comparison.Selection);
        Assert.True(comparison.TooFew);
        Assert.False(comparison.TooMany);
    }
}
