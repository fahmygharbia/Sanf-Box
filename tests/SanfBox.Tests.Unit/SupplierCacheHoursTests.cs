using SanfBox.Application.Settings;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The admin's cache hours have to be a setting a person can feel. That means two things are true together: the number the
/// build obeys is his when he set one, and the same cached row is reused or read again depending on it. These tests drive
/// the two functions the build itself calls, so a change in either shows up here.
/// </summary>
public sealed class SupplierCacheHoursTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void WithNoOverrideTheConfiguredDefaultIsWhatTheBuildObeys()
    {
        var settings = AppSettings.Default;

        Assert.Null(settings.SupplierCacheHours);
        Assert.Equal(24, settings.CacheHoursInForce(configuredDefault: 24));
        Assert.Equal(6, settings.CacheHoursInForce(configuredDefault: 6));
    }

    [Fact]
    public void AnOverrideWinsOverTheConfiguredDefault()
    {
        var settings = AppSettings.Default with { SupplierCacheHours = 2 };

        Assert.Equal(2, settings.CacheHoursInForce(configuredDefault: 24));
    }

    [Fact]
    public void AnOverrideOutsideTheRangeIsPulledBackToIt()
    {
        Assert.Equal(AppSettings.MaxCacheHours, (AppSettings.Default with { SupplierCacheHours = 5000 }).WithinRange().SupplierCacheHours);
        Assert.Equal(AppSettings.MinCacheHours, (AppSettings.Default with { SupplierCacheHours = 0 }).WithinRange().SupplierCacheHours);
        Assert.Null(AppSettings.Default.WithinRange().SupplierCacheHours);
    }

    /// <summary>
    /// The point of the setting: one cached pack, built two hours ago, is served under the default of a day and read again
    /// under an override of one hour. If this ever stops being true the setting is decoration.
    /// </summary>
    [Fact]
    public void TheSameCachedPackIsReusedUnderTheDefaultAndReadAgainUnderTheOverride()
    {
        var builtAt = Now.AddHours(-2);
        var configuredDefault = 24;

        var underDefault = PackCacheFreshness.IsFresh(
            builtAt,
            AppSettings.Default.CacheHoursInForce(configuredDefault),
            Now);
        var underOverride = PackCacheFreshness.IsFresh(
            builtAt,
            (AppSettings.Default with { SupplierCacheHours = 1 }).CacheHoursInForce(configuredDefault),
            Now);

        Assert.True(underDefault, "a two-hour-old pack is inside a day-long window");
        Assert.False(underOverride, "a two-hour-old pack is outside a one-hour window");
    }
}
