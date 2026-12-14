using SanfBox.Infrastructure.Images;

namespace SanfBox.Tests.Images;

public sealed class ProductNamePlausibilityTests
{
    [Theory]
    [InlineData("--- nw =-5_ Lanai &>_ nn ee a Nt a i] aay — -- oT ri ih")]
    [InlineData("/' Te < •")]
    [InlineData("1 2 3 4")]
    [InlineData("A1 B2 C3")]
    [InlineData("...")]
    [InlineData("")]
    [InlineData(null)]
    public void RefusesWhatOcrReturnsWhenThereIsNoName(string? line)
    {
        Assert.False(ProductNamePlausibility.IsAcceptable(line));
    }

    [Theory]
    [InlineData("كرسي استحمام سيليكون للاطفال")]
    [InlineData("Bardefu BF-5042 juicer")]
    [InlineData("طقم اكواب سيراميك 6 قطع")]
    [InlineData("Egg Sitter seat cushion")]
    public void AcceptsRealProductText(string line)
    {
        Assert.True(ProductNamePlausibility.IsAcceptable(line));
    }
}
