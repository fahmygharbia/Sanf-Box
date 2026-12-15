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
