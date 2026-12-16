using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A pass that cannot afford every due source has to choose: longest unread first, never-read before those, and the
/// ceiling reported rather than silently dropping the rest.
/// </summary>
public sealed class RefreshPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);

    private static RefreshPolicy Policy(int perRun) => new(TimeSpan.FromHours(12), perRun, MaxRefreshesPerDay: 100);

    [Fact]
    public void TheLongestUnreadSourcesComeFirst()
    {
        var candidates = new[]
        {
            new RefreshCandidate("recent", Now.AddHours(-13)),
            new RefreshCandidate("old", Now.AddDays(-9)),
            new RefreshCandidate("middle", Now.AddDays(-2)),
        };

        var plan = RefreshPlan.Of(candidates, Now, refreshesToday: 0, Policy(perRun: 2));

        Assert.Equal(["old", "middle"], plan.Due);
        Assert.Equal(1, plan.OverBudget);
    }

    [Fact]
    public void ASourceNeverReadComesBeforeOneThatWas()
    {
        var candidates = new[]
        {
            new RefreshCandidate("read-once", Now.AddDays(-30)),
            new RefreshCandidate("never", null),
        };

        var plan = RefreshPlan.Of(candidates, Now, refreshesToday: 0, Policy(perRun: 1));

        Assert.Equal(["never"], plan.Due);
        Assert.Equal(1, plan.OverBudget);
    }

    /// <summary>
    /// A read dated in the future has no age anybody can establish, so it is not more recent than everything else - it is
    /// as untrustworthy as a source never read. Ordering on the raw value left it until last, which is the opposite.
    /// </summary>
    [Fact]
    public void AFutureDatedReadSortsWithTheOldestRatherThanTheNewest()
    {
        var candidates = new[]
        {
            new RefreshCandidate("old", Now.AddDays(-9)),
            new RefreshCandidate("never", null),
            new RefreshCandidate("future", Now.AddHours(2)),
        };

        var plan = RefreshPlan.Of(candidates, Now, refreshesToday: 0, Policy(perRun: 2));

        // The two with no establishable age take the pass, and the source read nine days ago waits.
        Assert.Contains("future", plan.Due);
        Assert.Contains("never", plan.Due);
        Assert.DoesNotContain("old", plan.Due);
        Assert.Equal(1, plan.OverBudget);
    }

    [Fact]
    public void APausedSourceIsCountedAndNeverPlanned()
    {
        var candidates = new[]
        {
            new RefreshCandidate("off", null, Paused: true),
            new RefreshCandidate("on", null),
        };

        var plan = RefreshPlan.Of(candidates, Now, refreshesToday: 0, Policy(perRun: 10));

        Assert.Equal(["on"], plan.Due);
        Assert.Equal(1, plan.Paused);
    }

    [Fact]
    public void TheDaysCeilingStopsTheWholePass()
    {
        var candidates = new[] { new RefreshCandidate("a", null), new RefreshCandidate("b", null) };

        var plan = RefreshPlan.Of(candidates, Now, refreshesToday: 100, Policy(perRun: 10));

        Assert.Empty(plan.Due);
        Assert.Equal(2, plan.OverBudget);
    }

    [Fact]
    public void EveryCandidateIsAccountedFor()
    {
        var candidates = new[]
        {
            new RefreshCandidate("due", null),
            new RefreshCandidate("fresh", Now.AddHours(-1)),
            new RefreshCandidate("off", null, Paused: true),
        };

        var plan = RefreshPlan.Of(candidates, Now, refreshesToday: 0, Policy(perRun: 10));

        Assert.Equal(3, plan.Considered);
        Assert.Single(plan.Due);
        Assert.Equal(1, plan.NotDue);
        Assert.Equal(1, plan.Paused);
    }
}
