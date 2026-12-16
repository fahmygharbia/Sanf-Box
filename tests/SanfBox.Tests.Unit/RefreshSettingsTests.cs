using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The settings an admin owns, and the waiting rule that stops a broken source from being retried on every pass.
/// </summary>
public sealed class RefreshSettingsTests
{
    [Fact]
    public void SettingsAreBuiltFromTheNumbersAScreenHolds()
    {
        var settings = RefreshSettings.From(
            minimumAgeMinutes: 30,
            maxRefreshesPerRun: 5,
            maxRefreshesPerDay: 50,
            freshForMinutes: 60,
            staleForMinutes: 120);

        Assert.Equal(TimeSpan.FromMinutes(30), settings.Policy.MinimumAge);
        Assert.Equal(5, settings.Policy.MaxRefreshesPerRun);
        Assert.Equal(50, settings.Policy.MaxRefreshesPerDay);
        Assert.Equal(TimeSpan.FromMinutes(60), settings.Freshness.FreshFor);
        Assert.Equal(TimeSpan.FromMinutes(120), settings.Freshness.StaleFor);
    }

    [Fact]
    public void NonsenseSettingsAreCorrectedRatherThanKept()
    {
        var settings = RefreshSettings.From(-10, 0, 0, -5, -60).Validated();

        Assert.Equal(TimeSpan.Zero, settings.Policy.MinimumAge);
        Assert.Equal(1, settings.Policy.MaxRefreshesPerRun);
        Assert.Equal(1, settings.Policy.MaxRefreshesPerDay);
        Assert.Equal(TimeSpan.Zero, settings.Freshness.FreshFor);
        Assert.Equal(TimeSpan.Zero, settings.Freshness.StaleFor);
    }

    [Fact]
    public void AFailedSourceWaitsLongerEachTimeUpToACeiling()
    {
        var backoff = FailureBackoff.Default;

        Assert.Equal(TimeSpan.Zero, backoff.After(0));
        Assert.Equal(TimeSpan.FromMinutes(5), backoff.After(1));
        Assert.Equal(TimeSpan.FromMinutes(10), backoff.After(2));
        Assert.Equal(TimeSpan.FromMinutes(20), backoff.After(3));
        Assert.Equal(TimeSpan.FromHours(1), backoff.After(10));
    }

    [Fact]
    public void AVeryLargeFailureCountDoesNotWrapIntoRetryingImmediately()
    {
        // Doubling 40 times would overflow a long and produce a negative wait, which reads as "retry now".
        var wait = FailureBackoff.Default.After(40);

        Assert.Equal(TimeSpan.FromHours(1), wait);
        Assert.True(wait > TimeSpan.Zero);
    }

    /// <summary>
    /// A first wait large enough that doubling it wraps: the product of a huge tick count and the multiplier lands on a
    /// small positive number, which a backoff would hand back as a shorter wait than the first failure's. The guard has to
    /// come before the multiplication for this to hold.
    /// </summary>
    [Fact]
    public void AHugeFirstWaitSaturatesAtTheCeilingInsteadOfWrapping()
    {
        var first = TimeSpan.FromTicks((long.MaxValue / 4) + 1);
        var backoff = new FailureBackoff(first, TimeSpan.FromTicks(long.MaxValue));

        // The third failure multiplies by four, which is where the old code wrapped to a handful of ticks.
        Assert.Equal(TimeSpan.FromTicks(long.MaxValue), backoff.After(3));
    }

    [Fact]
    public void ASourceIsOnlyRetriedAfterItsWaitHasPassed()
    {
        var backoff = FailureBackoff.Default;
        var failedAt = new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);

        Assert.False(backoff.MayRetry(2, failedAt, failedAt.AddMinutes(9)));
        Assert.True(backoff.MayRetry(2, failedAt, failedAt.AddMinutes(10)));
    }
}
