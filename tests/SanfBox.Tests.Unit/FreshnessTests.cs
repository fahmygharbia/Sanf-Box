using SanfBox.Domain.Catalogue;
using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// Freshness is the difference between a price that is old and a price that must not be shown. The tests are about the
/// two edges and about the case where the age cannot be established at all.
/// </summary>
public sealed class FreshnessTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AReadingInsideItsFreshWindowIsFresh()
    {
        Assert.Equal(FreshnessState.Fresh, FreshnessPolicy.Default.Of(Now.AddHours(-23), Now));
    }

    [Fact]
    public void AReadingPastFreshButInsideStaleIsStale()
    {
        Assert.Equal(FreshnessState.Stale, FreshnessPolicy.Default.Of(Now.AddDays(-3), Now));
    }

    [Fact]
    public void AReadingPastBothWindowsIsExpired()
    {
        Assert.Equal(FreshnessState.Expired, FreshnessPolicy.Default.Of(Now.AddDays(-30), Now));
    }

    [Fact]
    public void AReadingDatedInTheFutureIsExpiredBecauseItsAgeCannotBeEstablished()
    {
        // The one case where "we do not know" must not be presented as current.
        Assert.Equal(FreshnessState.Expired, FreshnessPolicy.Default.Of(Now.AddHours(1), Now));
    }

    [Fact]
    public void AStaleWindowShorterThanTheFreshOneIsCorrected()
    {
        var policy = new FreshnessPolicy(TimeSpan.FromDays(2), TimeSpan.FromHours(1)).Validated();

        // The stale window is raised to the fresh one, which means this policy has no stale band at all: a reading is
        // fresh inside two days and expired after them. That is the honest consequence of the numbers given, and it is
        // asserted rather than papered over.
        Assert.Equal(TimeSpan.FromDays(2), policy.StaleFor);
        Assert.Equal(FreshnessState.Fresh, policy.Of(Now.AddDays(-1), Now));
        Assert.Equal(FreshnessState.Expired, policy.Of(Now.AddDays(-3), Now));
    }
}
