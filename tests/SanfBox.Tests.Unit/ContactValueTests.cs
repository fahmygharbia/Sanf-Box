using SanfBox.Domain.Channels;

namespace SanfBox.Tests.Unit;

/// <summary>
/// What a contact value has to look like per kind. The route that records a contact and the screen that shows it both read this one rule,
/// so a number that cannot be dialled or an address that cannot be mailed is refused where it is typed rather than discovered later.
/// </summary>
public sealed class ContactValueTests
{
    [Theory]
    [InlineData("+20 100 123 4567", "+201001234567")]
    [InlineData("0100-123-4567", "01001234567")]
    [InlineData("(202) 2345 6789", "20223456789")]
    public void APhoneNumberIsStoredAsDigitsWithAnOptionalPlus(string typed, string expected)
    {
        Assert.True(ContactValue.TryNormalise(ContactKind.Phone, typed, out var value, out var reason), reason);
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("+20 100")]
    [InlineData("call me")]
    [InlineData("+2010012345678901234")]
    public void APhoneNumberThatCannotBeDialledIsRefused(string typed)
    {
        Assert.False(ContactValue.TryNormalise(ContactKind.Phone, typed, out _, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Theory]
    [InlineData("sales@example.com", "sales@example.com")]
    [InlineData("Sales@Example.COM", "sales@example.com")]
    public void AnEmailKeepsOneAtSignAndGetsADomain(string typed, string expected)
    {
        Assert.True(ContactValue.TryNormalise(ContactKind.Email, typed, out var value, out var reason), reason);
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("sales.example.com")]
    [InlineData("sales@@example.com")]
    [InlineData("sales@example")]
    [InlineData("sales @example.com")]
    public void AnEmailThatCannotBeSentIsRefused(string typed)
    {
        Assert.False(ContactValue.TryNormalise(ContactKind.Email, typed, out _, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Theory]
    [InlineData("tarek_sales", "@tarek_sales")]
    [InlineData("@tarek_sales", "@tarek_sales")]
    public void AUsernameCarriesOneAtSignWhateverWasTyped(string typed, string expected)
    {
        Assert.True(ContactValue.TryNormalise(ContactKind.Username, typed, out var value, out var reason), reason);
        Assert.Equal(expected, value);
    }

    [Theory]
    [InlineData("ta")]
    [InlineData("tarek sales")]
    [InlineData("tarek-sales")]
    public void AUsernameThatIsNotAHandleIsRefused(string typed)
    {
        Assert.False(ContactValue.TryNormalise(ContactKind.Username, typed, out _, out _));
    }

    [Theory]
    [InlineData("https://example.com/shop")]
    [InlineData("http://example.com")]
    public void AWebsiteHasToBeAnAddress(string typed)
    {
        Assert.True(ContactValue.TryNormalise(ContactKind.Website, typed, out var value, out var reason), reason);
        Assert.Equal(typed, value);
    }

    [Theory]
    [InlineData("example.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com")]
    public void AWebsiteThatIsNotHttpIsRefused(string typed)
    {
        Assert.False(ContactValue.TryNormalise(ContactKind.Website, typed, out _, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Fact]
    public void AnythingElseIsKeptAsTypedAndAnEmptyValueIsAlwaysRefused()
    {
        Assert.True(ContactValue.TryNormalise(ContactKind.Other, "  مكتب الشحن  ", out var other, out _));
        Assert.Equal("مكتب الشحن", other);

        Assert.False(ContactValue.TryNormalise(ContactKind.Other, "   ", out _, out var reason));
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }
}
