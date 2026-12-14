using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Extraction;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The parser is where a price can be invented by accident, so these tests are written against real
/// post texts taken from the three channels.
/// </summary>
public sealed class PostTextParserTests
{
    [Fact]
    public void ReadsTheWholesalePriceAndLeavesTheNameClean()
    {
        var parsed = PostTextParser.Parse("كرسي استحمام سيليكون للاطفال\nسعر الجمله 440 ج");

        Assert.Equal("كرسي استحمام سيليكون للاطفال", parsed.Name);
        Assert.NotNull(parsed.UnitPrice);
        Assert.Equal(440m, parsed.UnitPrice!.Amount.Amount);
        Assert.Equal("EGP", parsed.UnitPrice.Amount.Currency);
        Assert.Equal(PriceKind.Unit, parsed.UnitPrice.Kind);
    }

    [Fact]
    public void TakesTheCodeOutOfTheName()
    {
        var parsed = PostTextParser.Parse("كرسي طعام للاطفال كود S300\nسعر الجمله 2300 ج");

        Assert.Equal("كرسي طعام للاطفال", parsed.Name);
        Assert.Equal("S300", parsed.Sku);
        Assert.Equal(2300m, parsed.UnitPrice!.Amount.Amount);
    }

    [Fact]
    public void ReadsACartonPriceAsCartonAndAUnitPriceAsUnit()
    {
        var parsed = PostTextParser.Parse("سرير اطفال\nسعر القطعه 155 جنيه\nسعر الكرتونة 1200 ج\nالكرتونة 8 قطع");

        Assert.Equal(155m, parsed.UnitPrice!.Amount.Amount);
        Assert.Equal(1200m, parsed.CartonPrice!.Amount.Amount);
        Assert.Equal(PriceKind.Carton, parsed.CartonPrice.Kind);
        Assert.Equal(8, parsed.UnitsPerCarton);
    }

    [Fact]
    public void ReadsArabicIndicDigits()
    {
        var parsed = PostTextParser.Parse("طقم اكواب\nسعر الجمله ١٥٠ ج");

        Assert.Equal(150m, parsed.UnitPrice!.Amount.Amount);
    }


    [Fact]
    public void APriceLineIsNeverTheProductName()
    {
        var parsed = PostTextParser.Parse("سعر القطعه 155");

        Assert.Null(parsed.Name);
        Assert.Equal(ProductNameVerdict.PriceLine, parsed.NameRejection);
        Assert.Equal(155m, parsed.UnitPrice!.Amount.Amount);
    }

    [Fact]
    public void ASoldOutNoticeIsNeverTheProductName()
    {
        var parsed = PostTextParser.Parse("تم النفاذ");

        Assert.Null(parsed.Name);
        Assert.Equal(ProductNameVerdict.Announcement, parsed.NameRejection);
    }

    [Fact]
    public void AShortRealNameStillWinsOverThePriceLineBelowIt()
    {
        var parsed = PostTextParser.Parse("طقم صواني\nسعر القطعه 155 جنيه\nتم النفاذ");

        Assert.Equal("طقم صواني", parsed.Name);
        Assert.Null(parsed.NameRejection);
        Assert.Equal(155m, parsed.UnitPrice!.Amount.Amount);
    }

    [Fact]
    public void TheRefusedLineIsKeptAsEvidence()
    {
        var parsed = PostTextParser.Parse("سعر الجمله 440 ج");

        Assert.Equal(ProductNameVerdict.PriceLine, parsed.NameRejection);
        Assert.Contains("440", parsed.RejectedNameSample!, StringComparison.Ordinal);
    }

    [Fact]
    public void APostThatIsOnlyAPriceHasNoName()
    {
        var parsed = PostTextParser.Parse("136ج");

        Assert.Null(parsed.Name);
        Assert.Equal(136m, parsed.UnitPrice!.Amount.Amount);
    }

    [Fact]
    public void DoesNotTreatACartonCountAsAPrice()
    {
        var parsed = PostTextParser.Parse("شنطة مدرسية\nالكرتونة 24 قطعة");

        Assert.Null(parsed.UnitPrice);
        Assert.Equal(24, parsed.UnitsPerCarton);
    }

    [Fact]
    public void APhoneNumberIsNotAName()
    {
        var parsed = PostTextParser.Parse("للتواصل 01278706667\nسعر الجمله 90 ج");

        Assert.NotEqual("01278706667", parsed.Name);
    }

    [Fact]
    public void AnEmptyPostYieldsNothing()
    {
        var parsed = PostTextParser.Parse(null);

        Assert.Null(parsed.Name);
        Assert.Empty(parsed.Prices);
        Assert.Null(parsed.UnitsPerCarton);
    }
}
