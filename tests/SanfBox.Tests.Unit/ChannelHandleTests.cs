using SanfBox.Domain.Channels;

namespace SanfBox.Tests.Unit;

public sealed class ChannelHandleTests
{
    [Theory]
    [InlineData("kidsworldstore", "kidsworldstore")]
    [InlineData("@kidsworldstore", "kidsworldstore")]
    [InlineData("https://t.me/kidsworldstore", "kidsworldstore")]
    [InlineData("https://t.me/s/kidsworldstore", "kidsworldstore")]
    [InlineData("  t.me/kidsworldstore?before=12  ", "kidsworldstore")]
    [InlineData("KidsWorldStore", "kidsworldstore")]
    [InlineData("1kidsworld", "1kidsworld")]
    [InlineData("https://t.me/24store", "24store")]
    public void AcceptsEveryShapeAPersonTypes(string input, string expected)
    {
        Assert.True(ChannelHandle.TryCreate(input, out var handle, out var reason));
        Assert.Null(reason);
        Assert.Equal(expected, handle.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("kids world")]
    [InlineData("https://t.me/+AbCdEfGhIjK")]
    [InlineData("+AbCdEfGhIjK")]
    public void RefusesWhatTelegramWouldRefuse(string input)
    {
        Assert.False(ChannelHandle.TryCreate(input, out _, out var reason));
        Assert.NotNull(reason);
    }

    /// <summary>
    /// A hyphen is not a character a username may hold, and this used to delete it instead of refusing it: "@my-shop" became
    /// "myshop", a different channel that would be read and served as if it were the one the person typed. The refusal is the
    /// answer, and it is the same sentence the other unusable characters get.
    /// </summary>
    [Theory]
    [InlineData("@my-shop")]
    [InlineData("my-shop")]
    [InlineData("https://t.me/my-shop")]
    [InlineData("@my.shop")]
    public void RefusesAHandleItWouldHaveToChangeToAccept(string input)
    {
        Assert.False(ChannelHandle.TryCreate(input, out var handle, out var reason));
        Assert.Equal("اسم القناة حروف إنجليزي وأرقام وشرطة سفلية بس.", reason);
        Assert.True(string.IsNullOrEmpty(handle.Value), "a refused handle carries no value");
    }

    /// <summary>
    /// Removing the silent clean-up must not take the decoration handling with it: the shapes a person actually pastes still
    /// canonicalise, including a t.me link that carries a query.
    /// </summary>
    [Theory]
    [InlineData("https://t.me/kidsworldstore?before=12", "kidsworldstore")]
    [InlineData("t.me/s/kidsworldstore", "kidsworldstore")]
    [InlineData("@Kidsworld_Store", "kidsworld_store")]
    public void StillReadsDecorationOffARealHandle(string input, string expected)
    {
        Assert.True(ChannelHandle.TryCreate(input, out var handle, out var reason), reason);
        Assert.Equal(expected, handle.Value);
    }
}

public sealed class ContactExtractorTests
{
    [Fact]
    public void ReadsThePhoneWhatsAppAndEmailTheBioPrints()
    {
        var contacts = ContactExtractor.FromAbout(
            "مكتب جملة لمستلزمات الاطفال\nللتواصل واتساب او فون 01278706667 و 01221456222\nwa.me/201060647049\ninfo@example.com");

        Assert.Contains(contacts, contact => contact.Kind == ContactKind.Phone && contact.Value == "+201278706667");
        Assert.Contains(contacts, contact => contact.Kind == ContactKind.WhatsApp && contact.Value == "+201060647049");
        Assert.Contains(contacts, contact => contact.Kind == ContactKind.Email && contact.Value == "info@example.com");
    }

    [Fact]
    public void DoesNotInventContactsWhenTheBioHasNone()
    {
        var contacts = ContactExtractor.FromAbout("منتجات اطفال بالجملة");

        Assert.Empty(contacts);
    }
}
