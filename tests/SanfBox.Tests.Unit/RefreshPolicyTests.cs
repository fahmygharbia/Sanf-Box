using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// SP-010's refresh bounds, decided before anything is fetched. Every uncertain case here resolves to "do not fetch",
/// because the expensive mistake is a crawl that keeps going, not a source read a little later.
/// </summary>
public sealed class RefreshPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ASourceNeverReadIsDueOnce()
    {
        var decision = RefreshPolicy.Default.Decide(null, Now, paused: false, refreshesToday: 0, refreshesThisRun: 0);

        Assert.Equal(RefreshDecision.Due, decision);
    }

    [Fact]
    public void ASourceReadInsideItsMinimumAgeIsNotDue()
    {
        var decision = RefreshPolicy.Default.Decide(Now.AddHours(-11), Now, paused: false, refreshesToday: 0, refreshesThisRun: 0);

        Assert.Equal(RefreshDecision.NotDue, decision);
    }

    [Fact]
    public void ASourceReadPastItsMinimumAgeIsDue()
    {
        var decision = RefreshPolicy.Default.Decide(Now.AddHours(-13), Now, paused: false, refreshesToday: 0, refreshesThisRun: 0);

        Assert.Equal(RefreshDecision.Due, decision);
    }

    [Fact]
    public void APausedSourceIsNeverFetchedHoweverOldItIs()
    {
        var decision = RefreshPolicy.Default.Decide(null, Now, paused: true, refreshesToday: 0, refreshesThisRun: 0);

        Assert.Equal(RefreshDecision.Paused, decision);
    }

    [Fact]
    public void TheDaysCeilingStopsTheRefreshRatherThanDeferringIt()
    {
        var decision = RefreshPolicy.Default.Decide(Now.AddDays(-2), Now, paused: false, refreshesToday: 200, refreshesThisRun: 0);

        Assert.Equal(RefreshDecision.OverBudget, decision);
    }

    [Fact]
    public void TheRunsCeilingIsSeparateFromTheDays()
    {
        var decision = RefreshPolicy.Default.Decide(Now.AddDays(-2), Now, paused: false, refreshesToday: 3, refreshesThisRun: 20);

        Assert.Equal(RefreshDecision.OverBudget, decision);
    }

    [Fact]
    public void AReadDatedInTheFutureIsTreatedAsNeverRead()
    {
        // The age of a future-dated read cannot be established, so there is no stored reading to trust: the source is due,
        // exactly as if it had never been read. The freshness rule reaches the same conclusion from the other side, where
        // a reading of unknown age is expired rather than current.
        var decision = RefreshPolicy.Default.Decide(Now.AddHours(2), Now, paused: false, refreshesToday: 0, refreshesThisRun: 0);

        Assert.Equal(RefreshDecision.Due, decision);
    }

    [Fact]
    public void LimitsThatMakeNoSenseAreCorrectedRatherThanTakenLiterally()
    {
        var policy = new RefreshPolicy(TimeSpan.FromMinutes(-5), MaxRefreshesPerRun: 0, MaxRefreshesPerDay: -1).Validated();

        Assert.Equal(TimeSpan.Zero, policy.MinimumAge);
        Assert.Equal(1, policy.MaxRefreshesPerRun);
        Assert.Equal(1, policy.MaxRefreshesPerDay);
    }
}
