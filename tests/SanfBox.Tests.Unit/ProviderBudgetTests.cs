using SanfBox.Application.Building;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The ceiling on spending, tested before it is trusted with money: a daily count per provider, a cap on calls in flight,
/// a record of every call that was allowed, and a refusal that says which limit was hit rather than a generic no.
/// </summary>
public sealed class ProviderBudgetTests
{
    private static ProviderBudget Budget(int perDay = 2, int concurrent = 1) =>
        new(new ProviderLimits(perDay, concurrent), TimeProvider.System);

    [Fact]
    public void TheDailyLimitStopsTheThirdCallAndSaysWhichLimitItWas()
    {
        var budget = Budget(perDay: 2, concurrent: 5);

        var first = budget.Begin("gemini");
        Assert.True(first.Allowed);
        budget.Release(first, "answered");
        var second = budget.Begin("gemini");
        Assert.True(second.Allowed);
        var third = budget.Begin("gemini");

        Assert.False(third.Allowed);
        Assert.Equal(ProviderRefusal.DailyLimit, third.Refusal);
        // The sentence names the provider so a screen can say which one ran out; the refusal itself is the assertion
        // that matters, and it is the enum above.
        Assert.Contains("gemini", third.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void OneProviderRunningOutDoesNotStopAnother()
    {
        var budget = Budget(perDay: 1, concurrent: 5);
        budget.Release(budget.Begin("gemini"), "answered");

        Assert.False(budget.Begin("gemini").Allowed);
        Assert.True(budget.Begin("cloudflare").Allowed);
    }

    [Fact]
    public void TheConcurrencyCapHoldsWhileCallsAreInFlight()
    {
        var budget = Budget(perDay: 10, concurrent: 1);

        var first = budget.Begin("gemini");
        var second = budget.Begin("gemini");

        Assert.True(first.Allowed);
        Assert.False(second.Allowed);
        Assert.Equal(ProviderRefusal.TooManyAtOnce, second.Refusal);

        // Releasing the first lets the next one through: the cap is on calls in flight, not a permanent lock.
        budget.Release(first, "answered");
        Assert.True(budget.Begin("gemini").Allowed);
    }

    [Fact]
    public void EveryAllowedCallIsInTheRecordWithItsOutcome()
    {
        var budget = Budget(perDay: 5, concurrent: 5);

        var answered = budget.Begin("gemini");
        budget.Release(answered, "answered", "gemini-2.5-flash");
        var failed = budget.Begin("cloudflare");
        budget.Release(failed, "failed");

        Assert.Equal(2, budget.Record.Count);
        Assert.Equal("answered", budget.Record[0].Outcome);
        Assert.Equal("gemini-2.5-flash", budget.Record[0].Model);
        Assert.Equal("failed", budget.Record[1].Outcome);
    }

    [Fact]
    public void ARefusedCallIsNotRecordedAsASpentOne()
    {
        var budget = Budget(perDay: 1, concurrent: 5);
        budget.Release(budget.Begin("gemini"), "answered");

        budget.Begin("gemini");

        // One call was made; the refusal is not a second one, and the record must not say it was.
        Assert.Single(budget.Record);
    }

    [Fact]
    public void ReleasingARefusedLeaseChangesNothing()
    {
        var budget = Budget(perDay: 1, concurrent: 5);
        budget.Release(budget.Begin("gemini"), "answered");
        var refused = budget.Begin("gemini");

        budget.Release(refused, "answered");

        Assert.Single(budget.Record);
        Assert.False(budget.Begin("gemini").Allowed);
    }

    [Fact]
    public void LimitsThatMakeNoSenseAreCorrectedRatherThanTakenLiterally()
    {
        var budget = new ProviderBudget(new ProviderLimits(0, 0), TimeProvider.System);

        Assert.Equal(1, budget.Limits.MaxCallsPerDay);
        Assert.Equal(1, budget.Limits.MaxConcurrentCalls);
        Assert.True(budget.Begin("gemini").Allowed);
    }
}
