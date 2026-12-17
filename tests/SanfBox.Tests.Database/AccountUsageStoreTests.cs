using SanfBox.Application.Settings;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The export counter against a real engine on both. What only a database can show: ten requests arriving together against a limit of
/// three leave exactly three successes and a count of three - the check is part of the increment, not a read that precedes it - and one
/// account's spending never touches another's.
/// </summary>
public abstract class AccountUsageStoreTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 21, 0, 0, TimeSpan.Zero);

    private EfAccountUsage Store() => new(Context);

    [Fact]
    public async Task TenRequestsAtOnceAgainstALimitOfThreeLeaveExactlyThree()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var window = AccountUsageWindow.Hour(AccountUsageWindow.ExportPrefix, Now);

        var answers = await Task.WhenAll(
            Enumerable.Range(0, 10).Select(_ => Store().TryConsumeAsync("account-1", window, 3, cancellationToken)));

        Assert.Equal(3, answers.Count(allowed => allowed));
        Assert.Equal(3, await Store().CountAsync("account-1", window, cancellationToken));
    }

    [Fact]
    public async Task AStaleBuildSlotIsReclaimedAndAFreshOneIsNot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var window = AccountUsageWindow.Build;
        var stale = AccountUsageWindow.SlotStaleAfter;

        // The only slot is taken by a build whose process then dies: nothing will ever release it.
        Assert.True(await Store().TryAcquireSlotAsync("account-1", window, 1, Now, stale, cancellationToken));

        // A take a little later still finds the slot held - a live build is not stolen from.
        Assert.False(await Store().TryAcquireSlotAsync("account-1", window, 1, Now.AddMinutes(30), stale, cancellationToken));

        // Past the reclaim age the holder is by definition gone, so the slot comes back without anyone touching the row by hand.
        Assert.True(await Store().TryAcquireSlotAsync("account-1", window, 1, Now + stale + TimeSpan.FromMinutes(1), stale, cancellationToken));
        Assert.Equal(1, await Store().CountAsync("account-1", window, cancellationToken));

        // And the reclaimed slot is now held by the new holder, not free for everyone.
        Assert.False(await Store().TryAcquireSlotAsync("account-1", window, 1, Now + stale + TimeSpan.FromMinutes(2), stale, cancellationToken));
    }

    [Fact]
    public async Task ABuildSlotIsGivenBackWhenTheBuildSettlesAndNeverBelowZero()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var window = AccountUsageWindow.Build;

        // Two slots, both taken: a third build is refused while they are held.
        Assert.True(await Store().TryConsumeAsync("account-1", window, 2, cancellationToken));
        Assert.True(await Store().TryConsumeAsync("account-1", window, 2, cancellationToken));
        Assert.False(await Store().TryConsumeAsync("account-1", window, 2, cancellationToken));

        // One build settles and its slot comes back - including when it settled by failing, which is why the release is not on the
        // success path only.
        await Store().ReleaseAsync("account-1", window, cancellationToken);
        Assert.True(await Store().TryConsumeAsync("account-1", window, 2, cancellationToken));
        Assert.False(await Store().TryConsumeAsync("account-1", window, 2, cancellationToken));

        // Releasing more often than anything was taken cannot drive the count below zero and hand out free slots.
        await Store().ReleaseAsync("account-1", window, cancellationToken);
        await Store().ReleaseAsync("account-1", window, cancellationToken);
        await Store().ReleaseAsync("account-1", window, cancellationToken);
        Assert.Equal(0, await Store().CountAsync("account-1", window, cancellationToken));

        // With nothing held, the whole allowance is available again - two of two - and the third is the one refused.
        Assert.True(await Store().TryConsumeAsync("account-1", window, 2, cancellationToken));
        Assert.True(await Store().TryConsumeAsync("account-1", window, 2, cancellationToken));
        Assert.False(await Store().TryConsumeAsync("account-1", window, 2, cancellationToken));
        Assert.Equal(2, await Store().CountAsync("account-1", window, cancellationToken));
    }

    [Fact]
    public async Task OneAccountsSpendingDoesNotTouchAnothersAndTheNextHourStartsAgain()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var window = AccountUsageWindow.Hour(AccountUsageWindow.ExportPrefix, Now);

        for (var use = 0; use < 3; use++)
        {
            Assert.True(await Store().TryConsumeAsync("account-1", window, 3, cancellationToken));
        }

        Assert.False(await Store().TryConsumeAsync("account-1", window, 3, cancellationToken));

        // The other account has its own allowance for the same hour.
        Assert.True(await Store().TryConsumeAsync("account-2", window, 3, cancellationToken));

        // And the hour after is a different window, so the first account may export again.
        var nextHour = AccountUsageWindow.Hour(AccountUsageWindow.ExportPrefix, Now.AddHours(1));
        Assert.NotEqual(window, nextHour);
        Assert.True(await Store().TryConsumeAsync("account-1", nextHour, 3, cancellationToken));
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerAccountUsageStoreTests : AccountUsageStoreTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresAccountUsageStoreTests : AccountUsageStoreTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
