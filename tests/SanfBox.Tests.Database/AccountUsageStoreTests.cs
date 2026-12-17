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
