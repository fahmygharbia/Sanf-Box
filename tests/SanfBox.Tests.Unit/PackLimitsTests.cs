using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The request boundary's caps, as tests: nothing a client sends can ask for an unbounded read, and a request that asks
/// for one is told the ceiling in a sentence rather than quietly given less.
/// </summary>
public sealed class PackLimitsTests
{
    [Fact]
    public void ARequestWithNoNumbersGetsTheDefaults()
    {
        Assert.True(PackLimits.TryNormalise(null, null, out var days, out var posts, out var refusal));

        Assert.Null(refusal);
        Assert.Equal(PackLimits.MaxDays, days);
        Assert.Equal(PackLimits.MaxPosts, posts);
    }

    [Fact]
    public void ARequestInsideTheCeilingsIsReadAsAsked()
    {
        Assert.True(PackLimits.TryNormalise(30, 500, out var days, out var posts, out _));

        Assert.Equal(30, days);
        Assert.Equal(500, posts);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(PackLimits.MaxDays + 1)]
    [InlineData(3650)]
    public void ADayCountOutsideTheWindowIsRefusedWithTheCeilingInTheSentence(int days)
    {
        Assert.False(PackLimits.TryNormalise(days, null, out _, out _, out var refusal));

        Assert.NotNull(refusal);
        Assert.Contains(PackLimits.MaxDays.ToString(System.Globalization.CultureInfo.InvariantCulture), refusal!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(PackLimits.MaxPosts + 1)]
    [InlineData(1000000)]
    public void APostCountOutsideTheCeilingIsRefusedToo(int posts)
    {
        Assert.False(PackLimits.TryNormalise(null, posts, out _, out _, out var refusal));

        Assert.NotNull(refusal);
        Assert.Contains(PackLimits.MaxPosts.ToString(System.Globalization.CultureInfo.InvariantCulture), refusal!, StringComparison.Ordinal);
    }
}
