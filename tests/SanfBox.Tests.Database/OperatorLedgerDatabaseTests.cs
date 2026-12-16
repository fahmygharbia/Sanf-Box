using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Building;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The operator history has to survive a restart, or a correction gets made twice and the audit trail means nothing.
/// These run against the real store and the real engine, because the thing being tested is the row.
/// </summary>
public abstract class OperatorLedgerDatabaseTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 16, 23, 0, 0, TimeSpan.Zero);

    private EfOperatorLedgerStore Store() => new(Context);

    [Fact]
    public async Task AHistorySurvivesARestartAndTheLatestDecisionWins()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Store().AppendAsync(new OperatorAction("row-1", OperatorActionKind.Suppress, "fahmy", At, "مكرر"), cancellationToken);
        await Store().AppendAsync(new OperatorAction("row-1", OperatorActionKind.Restore, "fahmy", At.AddMinutes(5), "مش مكرر"), cancellationToken);
        await Store().AppendAsync(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At.AddMinutes(6), "السعر اتغير", Field: "UnitPrice", OldValue: "240 EGP", NewValue: "260 EGP", Evidence: "https://cdn/x.jpg"), cancellationToken);
        await Store().AppendAsync(new OperatorAction("row-2", OperatorActionKind.Approve, "fahmy", At.AddMinutes(7), "اتأكدت منه"), cancellationToken);

        // A different store over a different context is what a restart sees.
        var history = await Store().HistoryAsync("row-1", cancellationToken);

        Assert.Equal(3, history.Count);
        Assert.Equal([OperatorActionKind.Suppress, OperatorActionKind.Restore, OperatorActionKind.Correct], history.Select(action => action.Kind));
        Assert.Equal("260 EGP", history[2].NewValue);
        Assert.Equal("https://cdn/x.jpg", history[2].Evidence);
        Assert.Equal(At.AddMinutes(6), history[2].At);

        var state = (await Store().LedgerAsync(cancellationToken)).For("row-1");
        Assert.False(state.Suppressed);
        Assert.Equal("260 EGP", state.Corrections["UnitPrice"]);

        // The second row's decision is its own and is not mixed in.
        Assert.True((await Store().LedgerAsync(cancellationToken)).For("row-2").Approved);
        Assert.Empty((await Store().LedgerAsync(cancellationToken)).For("row-2").Corrections);
    }

    [Fact]
    public async Task AnActionThatWouldProveNothingIsRefusedBeforeItIsStored()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Store().AppendAsync(new OperatorAction("row-1", OperatorActionKind.Suppress, "fahmy", At, "  "), cancellationToken));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Store().AppendAsync(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At, "بدون حقل", NewValue: "260 EGP"), cancellationToken));

        await using var context = Context();
        Assert.Equal(0, await context.OperatorActions.CountAsync(cancellationToken));
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerOperatorLedgerTests : OperatorLedgerDatabaseTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresOperatorLedgerTests : OperatorLedgerDatabaseTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
