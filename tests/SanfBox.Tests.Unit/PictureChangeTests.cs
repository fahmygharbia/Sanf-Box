using SanfBox.Domain.Catalogue;

namespace SanfBox.Tests.Unit;

/// <summary>
/// Whether a build has to fetch a picture again, which is the whole point of keeping it: the owner keeps pictures so the same
/// bytes are not pulled twice at full cost. These tests exist because a wrong answer here is either a wasted download on every
/// build or a picture that never updates.
/// </summary>
public sealed class PictureChangeTests
{
    [Fact]
    public void NothingKeptMeansFetch()
    {
        Assert.Equal(PictureDecision.Fetch, PictureChange.For(null, "https://cdn.example/p/1.jpg"));
        Assert.Equal(PictureDecision.Fetch, PictureChange.For("   ", "https://cdn.example/p/1.jpg"));
    }

    [Fact]
    public void TheSameAddressMeansReuse()
    {
        Assert.Equal(
            PictureDecision.Reuse,
            PictureChange.For("https://cdn.example/p/1.jpg", "https://cdn.example/p/1.jpg"));
    }

    [Fact]
    public void WhitespaceAroundAnAddressIsNotADifferentAddress()
    {
        Assert.Equal(
            PictureDecision.Reuse,
            PictureChange.For("  https://cdn.example/p/1.jpg \n", "https://cdn.example/p/1.jpg"));
    }

    [Fact]
    public void ADifferentAddressMeansFetch()
    {
        Assert.Equal(
            PictureDecision.Fetch,
            PictureChange.For("https://cdn.example/p/1.jpg", "https://cdn.example/p/1.jpg?v=2"));

        Assert.Equal(
            PictureDecision.Fetch,
            PictureChange.For("https://cdn.example/p/1.jpg", "https://cdn.example/p/2.jpg"));
    }

    [Fact]
    public void AnAddressIsComparedExactlyBecauseAPathIsCaseSensitive()
    {
        // A source that changes only the case of a path has published a different address, and this product must not assume
        // it is the same picture: the cost of a wrong reuse is showing the wrong picture for ever.
        Assert.Equal(
            PictureDecision.Fetch,
            PictureChange.For("https://cdn.example/P/1.jpg", "https://cdn.example/p/1.jpg"));
    }

    [Fact]
    public void AnAddressIsRequired()
    {
        Assert.Throws<ArgumentException>(() => PictureChange.For("https://cdn.example/p/1.jpg", " "));
    }
}
