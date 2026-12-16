using Microsoft.AspNetCore.Http;
using SanfBox.Api.Security;

namespace SanfBox.Tests.Unit;

public sealed class SecuritySwitchTests
{
    [Fact]
    public void EveryFeatureIsOffUntilItIsTurnedOn()
    {
        var options = new FeatureOptions();

        foreach (var feature in new[] { "Commercial", "PublicDirectory", "XlsxExport", "SupplierSelfService", "Ratings" })
        {
            Assert.False(options.IsEnabled(feature));
        }

        // A name nobody registered is not a feature that happens to be on.
        Assert.False(options.IsEnabled("SomethingNew"));
    }

    [Fact]
    public void ATurnedOnFeatureIsEnabled()
    {
        Assert.True(new FeatureOptions { Commercial = true }.IsEnabled("Commercial"));
        Assert.True(new FeatureOptions { XlsxExport = true }.IsEnabled("XlsxExport"));
    }

    [Theory]
    [InlineData("POST", true)]
    [InlineData("put", true)]
    [InlineData("PATCH", true)]
    [InlineData("DELETE", true)]
    [InlineData("GET", false)]
    [InlineData("HEAD", false)]
    [InlineData("OPTIONS", false)]
    public void OnlyStateChangingMethodsAreGuarded(string method, bool mutation)
    {
        Assert.Equal(mutation, ClientGuard.IsMutation(method));
    }

    [Fact]
    public void ARequestWithoutTheClientHeaderIsNotFromTheScreen()
    {
        var context = new DefaultHttpContext();
        Assert.False(ClientGuard.IsFromClient(context.Request));

        context.Request.Headers[ClientGuard.HeaderName] = ClientGuard.HeaderValue;
        Assert.True(ClientGuard.IsFromClient(context.Request));

        context.Request.Headers[ClientGuard.HeaderName] = "something-else";
        Assert.False(ClientGuard.IsFromClient(context.Request));
    }
}

public sealed class AuthRateLimiterTests
{
    [Fact]
    public void AnAddressMayTryTenTimesInsideTheWindow()
    {
        var clock = new MovableClock(DateTimeOffset.Parse("2026-12-16T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture));
        var limiter = new AuthRateLimiter(clock);

        for (var attempt = 1; attempt <= AuthRateLimiter.Limit; attempt++)
        {
            Assert.True(limiter.Allow("203.0.113.7"));
        }

        Assert.False(limiter.Allow("203.0.113.7"));

        // Another address is not affected by this one's attempts.
        Assert.True(limiter.Allow("198.51.100.9"));
    }

    [Fact]
    public void TheWindowOpensAgainAfterAMinute()
    {
        var start = DateTimeOffset.Parse("2026-12-16T10:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var clock = new MovableClock(start);
        var limiter = new AuthRateLimiter(clock);

        for (var attempt = 0; attempt < AuthRateLimiter.Limit; attempt++)
        {
            Assert.True(limiter.Allow("203.0.113.7"));
        }

        Assert.False(limiter.Allow("203.0.113.7"));
        Assert.True(limiter.RetryAfterSeconds("203.0.113.7") > 0);

        clock.Advance(AuthRateLimiter.Window + TimeSpan.FromSeconds(1));
        Assert.True(limiter.Allow("203.0.113.7"));
    }

    private sealed class MovableClock : TimeProvider
    {
        private DateTimeOffset _now;

        public MovableClock(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now = _now.Add(by);
    }
}
