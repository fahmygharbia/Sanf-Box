using SanfBox.Domain.Channels;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A link is built from a stored value and from nothing else. The case that matters most is the trunk zero: a page prints
/// 01278706667, WhatsApp wants 201278706667, and a link built from the printed form opens nothing at all - which is worse
/// than showing no link, because the person believes they are about to message the supplier.
/// </summary>
public sealed class ContactLinkTests
{
    [Theory]
    [InlineData("+20 127 870 6667", "201278706667")]
    [InlineData("01278706667", "201278706667")]
    [InlineData("00201278706667", "201278706667")]
    [InlineData("+201278706667", "201278706667")]
    [InlineData("(012) 7870-6667", "201278706667")]
    public void TheDigitsAreTheSameHoweverThePagePrintedTheNumber(string printed, string expected)
    {
        Assert.Equal(expected, ContactLink.Digits(printed));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("اتصل بينا")]
    [InlineData("12345")]
    public void AValueThatIsNotALineProducesNoDigits(string? value)
    {
        Assert.Null(ContactLink.Digits(value));
    }

    [Fact]
    public void APhoneBecomesAWhatsAppLinkAndAnAddressBecomesAMailto()
    {
        Assert.Equal("https://wa.me/201278706667", ContactLink.For(new SupplierContact(ContactKind.Phone, "01278706667")));
        Assert.Equal("https://wa.me/201278706667", ContactLink.For(new SupplierContact(ContactKind.WhatsApp, "+20 127 870 6667")));
        Assert.Equal("mailto:shop@example.com", ContactLink.For(new SupplierContact(ContactKind.Email, " shop@example.com ")));
        Assert.Equal("https://shop.example", ContactLink.For(new SupplierContact(ContactKind.Website, "shop.example")));
    }

    [Fact]
    public void NothingIsInventedWhenThereIsNothingToLinkTo()
    {
        // A username is not a link this product can open, and an address that is not an address opens nothing.
        Assert.Null(ContactLink.For(new SupplierContact(ContactKind.Username, "@kidsworldstore")));
        Assert.Null(ContactLink.For(new SupplierContact(ContactKind.Email, "not-an-address")));
        Assert.Null(ContactLink.For(new SupplierContact(ContactKind.Email, "two@at@example.com")));
        Assert.Null(ContactLink.For(new SupplierContact(ContactKind.Phone, "call us")));
        Assert.Null(ContactLink.For(new SupplierContact(ContactKind.Other, "anything")));
    }

    [Fact]
    public void AWebsiteThatAlreadyNamesItsSchemeIsNotGivenASecondOne()
    {
        Assert.Equal("http://shop.example/p", ContactLink.For(new SupplierContact(ContactKind.Website, "http://shop.example/p")));
        Assert.Equal("https://shop.example/p", ContactLink.For(new SupplierContact(ContactKind.Website, "https://shop.example/p")));
    }
}
