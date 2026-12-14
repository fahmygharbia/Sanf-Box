using System.Globalization;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Unit;

/// <summary>
/// Anything a merchant reads is Arabic. These are the refusals the screen shows word for word, so a new
/// English sentence in one of them turns the build red instead of reaching a supplier's screen.
/// </summary>
public sealed class MerchantMessageTests
{
    private static bool HasArabic(string text) =>
        text.Any(character => CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.OtherLetter && character >= 0x0600 && character <= 0x06FF);

    [Theory]
    [InlineData("")]
    [InlineData("a channel with spaces")]
    [InlineData("https://t.me/")]
    public void ARefusedChannelIsRefusedInArabic(string input)
    {
        Assert.False(ChannelHandle.TryCreate(input, out _, out var reason));
        Assert.True(HasArabic(reason!), $"the channel refusal is not Arabic: {reason}");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a shop")]
    [InlineData("ftp://getpalma.com")]
    [InlineData("https://")]
    public void ARefusedShopLinkIsRefusedInArabic(string input)
    {
        Assert.False(StoreAddress.TryCreate(input, out _, out var reason));
        Assert.True(HasArabic(reason!), $"the shop refusal is not Arabic: {reason}");
    }
}
