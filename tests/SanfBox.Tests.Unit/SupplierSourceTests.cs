using SanfBox.Domain.Suppliers;

namespace SanfBox.Tests.Unit;

public sealed class SupplierSourceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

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

    /// <summary>
    /// A value the product would have to change to accept is refused, not rewritten. These two used to be rows of the case
    /// above, asserting that "@tarek-wholesale" was stored as "tarekwholesale" - which is a different channel, read and served
    /// as if it were the one the person typed. Restated here as the refusal it now is.
    /// </summary>
    [Theory]
    [InlineData(SourceKind.TelegramChannel, "@tarek-wholesale")]
    [InlineData(SourceKind.TelegramChannel, "@old-shop")]
    public void AValueTheProductWouldHaveToChangeIsRefusedRatherThanRewritten(SourceKind kind, string typed)
    {
        Assert.False(SourceIdentity.TryCanonical(kind, typed, out var canonical, out var reason));
        Assert.Equal(string.Empty, canonical);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    /// <summary>
    /// A row a directory wrote before this form existed holds a key built from the hyphenated value it stored, and that row
    /// still has to be findable: the key derived from what it holds is the one a lookup asks for, and reading it back gives
    /// back exactly what was stored rather than a cleaned-up version of it.
    /// </summary>
    [Fact]
    public void ARowHoldingAnOlderValueStillDerivesTheKeyALookupAsksFor()
    {
        Assert.Equal("telegram:tarek-wholesale", SourceIdentity.Key(SourceKind.TelegramChannel, "tarek-wholesale"));
        Assert.Equal("tarek-wholesale", SourceIdentity.Canonical(SourceKind.TelegramChannel, "tarek-wholesale"));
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

        Assert.True(qualified.ReadableBy(null, Now));
        Assert.True(qualified.ReadableBy("anyone", Now));

        Assert.True(proposed.ReadableBy("acc-1", Now));
        Assert.False(proposed.ReadableBy("acc-2", Now));
        Assert.False(proposed.ReadableBy(null, Now));

        Assert.False(denied.ReadableBy("acc-1", Now));
        Assert.False(paused.ReadableBy("acc-1", Now));
    }

    [Fact]
    public void AQualifiedSourceStopsBeingReadableWhenItsExpiryPasses()
    {
        var source = Qualified(SourceKind.TelegramChannel, "shop") with { ExpiresAt = Now.AddDays(30) };

        Assert.Equal(SourceStatus.Qualified, source.StateAt(Now));
        Assert.True(source.ReadableBy(null, Now));

        // The clock is the only thing that changed: the row still says qualified, and the answer at the boundary is no.
        Assert.Equal(SourceStatus.Expired, source.StateAt(Now.AddDays(30)));
        Assert.False(source.ReadableBy(null, Now.AddDays(30)));
        Assert.False(source.ReadableBy("anyone", Now.AddDays(31)));
    }

    [Fact]
    public void AMomentIsComparedAtThePrecisionStorageKeeps()
    {
        // A tick is 100ns and the engines keep microseconds, so the last digit of a .NET value never survives a round
        // trip. The end date is cut to that precision when it is written and the clock is cut the same way when it is
        // compared, so the boundary does not turn on a digit the database never held.
        var ends = new DateTimeOffset(2027, 1, 19, 12, 22, 56, TimeSpan.Zero).AddTicks(6_894_697);
        var stored = StoredMoment.Of(ends);

        Assert.Equal(6_894_690, stored.Ticks % TimeSpan.TicksPerSecond);
        Assert.Equal(stored, StoredMoment.Of(stored));

        var source = Qualified(SourceKind.TelegramChannel, "shop") with { ExpiresAt = stored };

        // One tick before the stored end: still readable. At the stored end: expired, exactly.
        Assert.Equal(SourceStatus.Qualified, source.StateAt(stored.AddTicks(-1)));
        Assert.Equal(SourceStatus.Expired, source.StateAt(stored));
        Assert.Equal(SourceStatus.Expired, source.StateAt(stored.AddTicks(9)));
    }

    [Fact]
    public void AQualifiedSourceWithNoExpiryNeverExpires()
    {
        // Expiration is optional. Absent means no end date, not a default period imposed on the source.
        var source = Qualified(SourceKind.TelegramChannel, "shop");

        Assert.Null(source.ExpiresAt);
        Assert.Equal(SourceStatus.Qualified, source.StateAt(Now.AddYears(50)));
        Assert.True(source.ReadableBy(null, Now.AddYears(50)));
    }

    [Fact]
    public void ARevokedSourceStaysRevokedWhateverTheDateAndWhateverItWasBefore()
    {
        var revoked = Qualified(SourceKind.TelegramChannel, "shop") with { Status = SourceStatus.Revoked, ExpiresAt = Now.AddDays(30) };

        Assert.Equal(SourceStatus.Revoked, revoked.StateAt(Now));
        Assert.Equal(SourceStatus.Revoked, revoked.StateAt(Now.AddYears(10)));
        Assert.False(revoked.ReadableBy(null, Now));
        Assert.False(revoked.ReadableBy("anyone", Now.AddYears(10)));
    }

    [Fact]
    public void RevocationIsOnlyUndoneByAnExplicitReauthorisation()
    {
        // The ordinary admin moves: nothing leaves revoked on its own, and no clock does it.
        Assert.False(SourceAuthorization.MayMoveTo(SourceStatus.Revoked, SourceStatus.Qualified, reauthorising: false));
        Assert.False(SourceAuthorization.MayMoveTo(SourceStatus.Revoked, SourceStatus.Paused, reauthorising: false));
        Assert.True(SourceAuthorization.MayMoveTo(SourceStatus.Revoked, SourceStatus.Qualified, reauthorising: true));

        // An expired source is renewed, not reauthorised: it was allowed and the permission ran out.
        Assert.True(SourceAuthorization.MayMoveTo(SourceStatus.Expired, SourceStatus.Qualified, reauthorising: false));
        Assert.True(SourceAuthorization.MayMoveTo(SourceStatus.Qualified, SourceStatus.Revoked, reauthorising: false));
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

        Assert.Empty(supplier.ReadableSources(null, Now));
        Assert.False(supplier.UsableBy(null, Now));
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

        Assert.Empty(supplier.ReadableSources("acc-1", Now));
        Assert.False(supplier.UsableBy("acc-1", Now));
        Assert.False(supplier.InDirectory);
    }

    [Fact]
    public void ASupplierWithNoOnlineSourceIsAllowed()
    {
        SupplierSource manual = new(SourceKind.Manual, "typed by the operator", SourceStatus.Qualified, null, null);

        var visible = new Supplier("s2", "مندوب", SupplierVisibility.Visible, [manual], [], null, null);
        Assert.True(visible.IsManualOnly);
        Assert.True(visible.UsableBy(null, Now));

        // Hiding is a real control: a hidden supplier takes no part in a build, manual or not.
        var hidden = visible with { Visibility = SupplierVisibility.Hidden };
        Assert.True(hidden.IsManualOnly);
        Assert.False(hidden.UsableBy(null, Now));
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
        Assert.Equal(2, supplier.ReadableSources(null, Now).Count());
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
