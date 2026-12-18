using SanfBox.Domain.Suppliers;

namespace SanfBox.Tests.Unit;

public sealed class SupplierSourceTests
{
    private static SupplierSource Qualified(SourceKind kind, string value) =>
        new(kind, value, SourceStatus.Qualified, null, DateTimeOffset.Parse("2026-12-16T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));

    [Fact]
    public void TwoKindsWithTheSameValueAreTwoDifferentSources()
    {
        // The collision review found: a channel called "shop" and a typed record called "shop" must never
        // share an identity, or adding the second answers with the first - possibly another supplier's.
        var channel = SourceIdentity.Key(SourceKind.TelegramChannel, "@shop");
        var manual = SourceIdentity.Key(SourceKind.Manual, "shop");

        Assert.NotEqual(channel, manual);
        Assert.Equal("telegram", SourceIdentity.KindOf(channel));
        Assert.Equal("manual", SourceIdentity.KindOf(manual));
        Assert.Equal("shop", SourceIdentity.ValueOf(channel));
        Assert.Equal("shop", SourceIdentity.ValueOf(manual));
    }

    [Theory]
    [InlineData(SourceKind.TelegramChannel, "@Tarek_Wholesale", "tarek_wholesale")]
    [InlineData(SourceKind.TelegramChannel, "https://t.me/s/tarek_wholesale", "tarek_wholesale")]
    [InlineData(SourceKind.TelegramChannel, "  tarek_wholesale  ", "tarek_wholesale")]
    [InlineData(SourceKind.TelegramChannel, "@tarek-wholesale", "tarekwholesale")]
    // The row a directory wrote before this form existed holds "telegram:tarek-wholesale"; the key derived from the
    // value it stores is the one a lookup asks for today, which is what lets the lookup find that row at all.
    [InlineData(SourceKind.TelegramChannel, "@old-shop", "oldshop")]
    [InlineData(SourceKind.Website, "https://Shop.Example/path?x=1", "https://shop.example")]
    [InlineData(SourceKind.Manual, "  record  ", "record")]
    public void AValueIsWrittenInOneCanonicalFormForItsKind(SourceKind kind, string typed, string stored)
    {
        // A screen that adds an at-sign back for the reader must not meet a value that already carries one: the
        // admin directory printed "@@tarek-wholesale" for exactly that reason.
        Assert.True(SourceIdentity.TryCanonical(kind, typed, out var canonical, out _));
        Assert.Equal(stored, canonical);

        // The identity key of the typed form and of the canonical form are the same key, which is what keeps one
        // source one source however it was written.
        Assert.Equal(SourceIdentity.Key(kind, typed), SourceIdentity.Key(kind, canonical));
    }

    [Fact]
    public void AStoredValueThatCannotBeParsedIsReadBackAsTypedRatherThanInvented()
    {
        Assert.Equal("@", SourceIdentity.Canonical(SourceKind.TelegramChannel, "@"));
        Assert.Equal(string.Empty, SourceIdentity.Canonical(SourceKind.Website, null));
    }

    [Theory]
    [InlineData("kidsworldstore", "telegram:kidsworldstore")]
    [InlineData("@KidsWorldStore", "telegram:kidsworldstore")]
    [InlineData("https://t.me/kidsworldstore", "telegram:kidsworldstore")]
    [InlineData("https://t.me/s/kidsworldstore", "telegram:kidsworldstore")]
    [InlineData("t.me/kidsworldstore/1234", "telegram:kidsworldstore")]
    public void OneChannelTypedSixWaysIsOneSource(string typed, string key)
    {
        Assert.Equal(key, SourceIdentity.Key(SourceKind.TelegramChannel, typed));
    }

    [Theory]
    [InlineData("https://www.Example.com/shop?page=2", "website:example.com")]
    [InlineData("example.com", "website:example.com")]
    [InlineData("http://example.com/", "website:example.com")]
    [InlineData("WWW.EXAMPLE.COM", "website:example.com")]
    public void OneWebsiteTypedFourWaysIsOneSource(string typed, string key)
    {
        Assert.Equal(key, SourceIdentity.Key(SourceKind.Website, typed));
    }

    [Fact]
    public void ASourceIsReadableOnlyWhenItIsQualifiedOrTheProposerAsks()
    {
        var qualified = Qualified(SourceKind.TelegramChannel, "shop");
        var proposed = new SupplierSource(SourceKind.TelegramChannel, "other", SourceStatus.Proposed, "acc-1", null);
        var denied = new SupplierSource(SourceKind.TelegramChannel, "gone", SourceStatus.Denied, "acc-1", null);
        var paused = new SupplierSource(SourceKind.TelegramChannel, "later", SourceStatus.Paused, null, null);

        Assert.True(qualified.ReadableBy(null));
        Assert.True(qualified.ReadableBy("anyone"));

        Assert.True(proposed.ReadableBy("acc-1"));
        Assert.False(proposed.ReadableBy("acc-2"));
        Assert.False(proposed.ReadableBy(null));

        Assert.False(denied.ReadableBy("acc-1"));
        Assert.False(paused.ReadableBy("acc-1"));
    }

    [Fact]
    public void AWebsiteKeepsANonDefaultPortInItsIdentityAndDropsADefaultOne()
    {
        var withPort = SourceIdentity.Key(SourceKind.Website, "https://blocked-store.example:8443/");
        var bare = SourceIdentity.Key(SourceKind.Website, "https://blocked-store.example/");
        var defaultHttps = SourceIdentity.Key(SourceKind.Website, "https://blocked-store.example:443/");
        var defaultHttp = SourceIdentity.Key(SourceKind.Website, "http://blocked-store.example:80/");

        // A shop on :8443 is not the shop on :443, and a default port is the same address as no port at all.
        Assert.NotEqual(bare, withPort);
        Assert.Contains("8443", withPort, StringComparison.Ordinal);
        Assert.Equal(bare, defaultHttps);
        Assert.Equal(bare, defaultHttp);
        Assert.Equal(withPort, SourceIdentity.Key(SourceKind.Website, "blocked-store.example:8443"));
    }

    [Fact]
    public void AVisibilityThatIsNotTheKnownVisibleValueIsNotReadable()
    {
        // A hand-written body can carry a number that parses but names nothing. It must fail closed.
        var undefined = (SupplierVisibility)2;
        var supplier = new Supplier(
            "s4",
            "shop",
            undefined,
            [Qualified(SourceKind.TelegramChannel, "shop")],
            [],
            null,
            null);

        Assert.Empty(supplier.ReadableSources(null));
        Assert.False(supplier.UsableBy(null));
        Assert.False(supplier.InDirectory);
    }

    [Fact]
    public void AHiddenSupplierHasNoReadableSourcesAtAll()
    {
        var supplier = new Supplier(
            "s1",
            "shop",
            SupplierVisibility.Hidden,
            [Qualified(SourceKind.TelegramChannel, "shop")],
            [],
            null,
            null);

        Assert.Empty(supplier.ReadableSources("acc-1"));
        Assert.False(supplier.UsableBy("acc-1"));
        Assert.False(supplier.InDirectory);
    }

    [Fact]
    public void ASupplierWithNoOnlineSourceIsAllowed()
    {
        SupplierSource manual = new(SourceKind.Manual, "typed by the operator", SourceStatus.Qualified, null, null);

        var visible = new Supplier("s2", "مندوب", SupplierVisibility.Visible, [manual], [], null, null);
        Assert.True(visible.IsManualOnly);
        Assert.True(visible.UsableBy(null));

        // Hiding is a real control: a hidden supplier takes no part in a build, manual or not.
        var hidden = visible with { Visibility = SupplierVisibility.Hidden };
        Assert.True(hidden.IsManualOnly);
        Assert.False(hidden.UsableBy(null));
    }

    [Fact]
    public void TwoHandlesForOneShopShareTheSupplierKey()
    {
        var supplier = new Supplier(
            "s3",
            "shop",
            SupplierVisibility.Visible,
            [Qualified(SourceKind.TelegramChannel, "@shop"), Qualified(SourceKind.Website, "https://www.shop.com/")],
            [],
            "أدوات منزلية",
            "EG");

        Assert.Equal("shop", SourceIdentity.SupplierKey(supplier.Sources));
        Assert.True(supplier.InDirectory);
        Assert.Equal(2, supplier.ReadableSources(null).Count());
    }

    [Fact]
    public void TwoSpellingsOfOneTitleCompareEqual()
    {
        Assert.Equal(
            SourceIdentity.TitleKey("شركة  القناوى"),
            SourceIdentity.TitleKey("شركه القناوي"));
    }

    [Fact]
    public void AnEmptyValueHasNoIdentity()
    {
        Assert.Equal(string.Empty, SourceIdentity.Key(SourceKind.TelegramChannel, "   "));
        Assert.Equal(string.Empty, SourceIdentity.SupplierKey([]));
    }
}
