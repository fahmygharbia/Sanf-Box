using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// One source's answer, and the order between the rules: switched off beats waiting, waiting beats being due, and the
/// ceilings come last.
/// </summary>
public sealed class SourceRefreshTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);

    private static readonly SourceRefreshRules Rules = SourceRefreshRules.Default;

    private static SourceRefreshDecision Decide(
        RefreshCandidate candidate,
        int failures = 0,
        DateTimeOffset? lastFailureAt = null,
        int refreshesToday = 0,
        int refreshesThisRun = 0) =>
        Rules.Of(candidate, failures, lastFailureAt, Now, refreshesToday, refreshesThisRun);

    [Fact]
    public void ADueSourceIsRead()
    {
        Assert.True(Decide(new RefreshCandidate("a", null)).ShouldRead);
    }

    [Fact]
    public void APausedSourceIsNeverReadEvenWhenItIsDue()
    {
        var decision = Decide(new RefreshCandidate("a", null, Paused: true), failures: 3, lastFailureAt: Now.AddHours(-1));

        Assert.Equal(SourceRefresh.Paused, decision.Decision);
    }

    [Fact]
    public void ASourceInsideItsBackoffWaitsEvenWhenItIsDue()
    {
        // Two failures in a row means a ten-minute wait.
        var decision = Decide(new RefreshCandidate("a", null), failures: 2, lastFailureAt: Now.AddMinutes(-9));

        Assert.Equal(SourceRefresh.WaitingForRetry, decision.Decision);
        Assert.Equal(Now.AddMinutes(1), decision.RetryAt);
    }

    [Fact]
    public void ASourcePastItsBackoffIsReadAgain()
    {
        var decision = Decide(new RefreshCandidate("a", null), failures: 2, lastFailureAt: Now.AddMinutes(-11));

        Assert.True(decision.ShouldRead);
        Assert.Null(decision.RetryAt);
    }

    [Fact]
    public void AFailureRecordedInTheFutureWaitsAFullBackoffFromNowRatherThanRetryingImmediately()
    {
        var decision = Decide(new RefreshCandidate("a", null), failures: 1, lastFailureAt: Now.AddMinutes(30));

        Assert.Equal(SourceRefresh.WaitingForRetry, decision.Decision);
        Assert.Equal(Now.AddMinutes(5), decision.RetryAt);
    }

    [Fact]
    public void TheCeilingsComeAfterTheAgeRule()
    {
        var decision = Decide(new RefreshCandidate("a", null), refreshesThisRun: 20);

        Assert.Equal(SourceRefresh.OverBudget, decision.Decision);
    }

    [Fact]
    public void ASourceReadRecentlyIsNotDueEvenWithNoFailures()
    {
        var decision = Decide(new RefreshCandidate("a", Now.AddHours(-1)));

        Assert.Equal(SourceRefresh.NotDue, decision.Decision);
    }
}
