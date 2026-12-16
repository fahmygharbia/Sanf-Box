using SanfBox.Domain.Extraction;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The plan asks for image prices to be read on evidence instead of refused outright, and names the failure that
/// comes with it: a price confused with a code. Each test here is one of those two directions, so a future change
/// that quietly trusts the model again fails by name.
/// </summary>
public sealed class PicturePriceTests
{
    private const double Floor = 0.7;

    [Fact]
    public void ACaptionPriceAlwaysBeatsAPicturePrice()
    {
        var decision = PicturePrice.Decide(fromPicture: 400m, confidence: 0.95, Floor, fromCaption: 40m, sku: "SKU-77");

        Assert.Equal(PicturePriceVerdict.CaptionHasOne, decision.Verdict);
        Assert.Equal(40m, decision.Amount);
        Assert.False(decision.NeedsReview);
    }

    [Fact]
    public void ASurePicturePriceIsUsedWhenTheCaptionHasNone()
    {
        var decision = PicturePrice.Decide(fromPicture: 40m, confidence: 0.95, Floor, fromCaption: null, sku: "SKU-77");

        Assert.Equal(PicturePriceVerdict.Use, decision.Verdict);
        Assert.Equal(40m, decision.Amount);
        Assert.False(decision.NeedsReview);
    }

    [Fact]
    public void DigitsThatAreTheProductsCodeAreNotAPrice()
    {
        var decision = PicturePrice.Decide(fromPicture: 40m, confidence: 0.95, Floor, fromCaption: null, sku: "SKU-40");

        Assert.Equal(PicturePriceVerdict.LooksLikeTheCode, decision.Verdict);
        Assert.Null(decision.Amount);
        Assert.True(decision.NeedsReview);
    }

    [Fact]
    public void ACodeWithLeadingZerosStillMatchesItsPrice()
    {
        var decision = PicturePrice.Decide(fromPicture: 40m, confidence: 0.95, Floor, fromCaption: null, sku: "040");

        Assert.Equal(PicturePriceVerdict.LooksLikeTheCode, decision.Verdict);
    }

    [Theory]
    [InlineData("SKU-٤٠")]
    [InlineData("SKU-۴۰")]
    [InlineData("٤٠")]
    public void ACodeWrittenInArabicOrPersianDigitsIsStillTheCode(string sku)
    {
        // The model copies what it sees, and suppliers write codes in Arabic-Indic or Persian digits. Compared as
        // ASCII on both sides, this is the code 40 and not a different number that happens to look like a price.
        var decision = PicturePrice.Decide(fromPicture: 40m, confidence: 0.95, Floor, fromCaption: null, sku);

        Assert.Equal(PicturePriceVerdict.LooksLikeTheCode, decision.Verdict);
        Assert.Null(decision.Amount);
    }

    [Theory]
    [InlineData("SKU-٤١")]
    [InlineData("SKU-۴۱")]
    public void ACodeInAnotherScriptThatIsNotThePriceDoesNotRefuseIt(string sku)
    {
        // 41 is not 40: normalising the digits must not turn every Arabic-Indic code into a refusal.
        var decision = PicturePrice.Decide(fromPicture: 40m, confidence: 0.95, Floor, fromCaption: null, sku);

        Assert.Equal(PicturePriceVerdict.Use, decision.Verdict);
        Assert.Equal(40m, decision.Amount);
    }

    [Fact]
    public void APriceThatOnlyContainsTheCodeIsStillAPrice()
    {
        // The code is 40 and the price is 400: catching that as "the code" would throw a real price away.
        var decision = PicturePrice.Decide(fromPicture: 400m, confidence: 0.95, Floor, fromCaption: null, sku: "SKU-40");

        Assert.Equal(PicturePriceVerdict.Use, decision.Verdict);
        Assert.Equal(400m, decision.Amount);
    }

    [Fact]
    public void AModelThatSaysItIsUnsureIsNotBelieved()
    {
        var decision = PicturePrice.Decide(fromPicture: 40m, confidence: 0.4, Floor, fromCaption: null, sku: "SKU-77");

        Assert.Equal(PicturePriceVerdict.NotSureEnough, decision.Verdict);
        Assert.Null(decision.Amount);
        Assert.True(decision.NeedsReview);
    }

    [Fact]
    public void NoPriceAnywhereIsNotAnInvention()
    {
        var decision = PicturePrice.Decide(fromPicture: null, confidence: 0.99, Floor, fromCaption: null, sku: null);

        Assert.Equal(PicturePriceVerdict.NoPrice, decision.Verdict);
        Assert.Null(decision.Amount);
        Assert.False(decision.NeedsReview);
    }
}
