using SanfBox.Application.Building;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A ceiling a restart clears is not a ceiling. These tests give the budget a store, spend through it, and then build a
/// fresh budget over the same store the way a new process would: the remaining allowance has to be what it was.
/// </summary>
public sealed class ProviderBudgetRestartTests
{
    [Fact]
    public async Task ARestartInsideTheDayDoesNotHandOutAFreshAllowance()
    {
        var store = new MemoryStore();
        var first = new ProviderBudget(new ProviderLimits(MaxCallsPerDay: 2, MaxConcurrentCalls: 5), TimeProvider.System, store);
        await first.HydrateAsync(TestContext.Current.CancellationToken);

        var one = first.Begin("gemini");
        await first.ReleaseAsync(one, "answered", cancellationToken: TestContext.Current.CancellationToken);
        var two = first.Begin("gemini");
        await first.ReleaseAsync(two, "answered", cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(first.Begin("gemini").Allowed);

        // The process restarts: a new budget, the same store, the same day.
        var second = new ProviderBudget(new ProviderLimits(MaxCallsPerDay: 2, MaxConcurrentCalls: 5), TimeProvider.System, store);
        await second.HydrateAsync(TestContext.Current.CancellationToken);

        Assert.False(second.Begin("gemini").Allowed);
        Assert.Equal(2, store.Counts["gemini"]);
        Assert.Equal(2, store.Calls.Count);
    }

    [Fact]
    public async Task ARestartWithAllowanceLeftKeepsTheAllowanceThatIsLeft()
    {
        var store = new MemoryStore();
        var first = new ProviderBudget(new ProviderLimits(MaxCallsPerDay: 3, MaxConcurrentCalls: 5), TimeProvider.System, store);
        await first.HydrateAsync(TestContext.Current.CancellationToken);
        await first.ReleaseAsync(first.Begin("cloudflare"), "answered", cancellationToken: TestContext.Current.CancellationToken);

        var second = new ProviderBudget(new ProviderLimits(MaxCallsPerDay: 3, MaxConcurrentCalls: 5), TimeProvider.System, store);
        await second.HydrateAsync(TestContext.Current.CancellationToken);

        // Two of three are left, not three.
        Assert.True(second.Begin("cloudflare").Allowed);
        Assert.True(second.Begin("cloudflare").Allowed);
        Assert.False(second.Begin("cloudflare").Allowed);
    }

    [Fact]
    public async Task YesterdayDoesNotCountAgainstToday()
    {
        var store = new MemoryStore();
        store.Counts["gemini"] = 5;
        store.Days["gemini"] = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-1);

        var budget = new ProviderBudget(new ProviderLimits(MaxCallsPerDay: 5, MaxConcurrentCalls: 5), TimeProvider.System, store);
        await budget.HydrateAsync(TestContext.Current.CancellationToken);

        Assert.True(budget.Begin("gemini").Allowed);
    }

    [Fact]
    public async Task AStoreThatCannotBeReadClosesThePaidPathInsteadOfOpeningIt()
    {
        var budget = new ProviderBudget(
            new ProviderLimits(MaxCallsPerDay: 10, MaxConcurrentCalls: 5),
            TimeProvider.System,
            new BrokenStore());

        var hydrate = await Record.ExceptionAsync(() => budget.HydrateAsync(TestContext.Current.CancellationToken));
        Assert.NotNull(hydrate);

        // The allowance could not be established, so nothing paid may run: the refusal is its own reason, not a limit.
        var lease = budget.Begin("gemini");
        Assert.False(lease.Allowed);
        Assert.Equal(ProviderRefusal.AllowanceUnknown, lease.Refusal);
        Assert.False(budget.Established);
    }

    [Fact]
    public void ABudgetWithNoStoreIsUnestablishedAndRefusesPaidCalls()
    {
        // This is the CLI's position: no storage of its own, so no way to know what was spent before this run.
        var budget = new ProviderBudget(new ProviderLimits(MaxCallsPerDay: 10, MaxConcurrentCalls: 5), TimeProvider.System);

        var lease = budget.Begin("gemini");

        Assert.False(lease.Allowed);
        Assert.Equal(ProviderRefusal.AllowanceUnknown, lease.Refusal);
        Assert.Contains("محليًا", lease.Sentence, StringComparison.Ordinal);
    }

    private sealed class BrokenStore : IProviderUsageStore
    {
        public Task<IReadOnlyDictionary<string, int>> CountsAsync(DateOnly day, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the usage table is not there");

        public Task RecordAsync(ProviderCall call, DateOnly day, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("the usage table is not there");
    }

    private sealed class MemoryStore : IProviderUsageStore
    {
        public Dictionary<string, int> Counts { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, DateOnly> Days { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<ProviderCall> Calls { get; } = [];

        public Task<IReadOnlyDictionary<string, int>> CountsAsync(DateOnly day, CancellationToken cancellationToken)
        {
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var counts = Counts
                .Where(pair => Days.TryGetValue(pair.Key, out var stored) ? stored == day : day == today)
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);

            return Task.FromResult<IReadOnlyDictionary<string, int>>(counts);
        }

        public Task RecordAsync(ProviderCall call, DateOnly day, CancellationToken cancellationToken)
        {
            Counts[call.Provider] = Counts.GetValueOrDefault(call.Provider) + 1;
            Days[call.Provider] = day;
            Calls.Add(call);
            return Task.CompletedTask;
        }
    }
}
