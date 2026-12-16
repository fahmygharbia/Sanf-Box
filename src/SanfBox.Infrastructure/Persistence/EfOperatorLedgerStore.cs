using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Building;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The operator history in the product's own database. Append-only: a decision is a row, and the current state of a row
/// is worked out from its decisions in order rather than stored beside them, so the two cannot disagree.
/// </summary>
public sealed class EfOperatorLedgerStore : IOperatorLedgerStore
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfOperatorLedgerStore(Func<SanfBoxDbContext> contexts)
    {
        _contexts = contexts;
    }

    public async Task<IReadOnlyList<OperatorAction>> HistoryAsync(string rowKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rowKey);
        await using var context = _contexts();

        var rows = await context.OperatorActions
            .Where(row => row.RowKey == rowKey)
            .OrderBy(row => row.At)
            .ThenBy(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(ToAction)];
    }

    public async Task<OperatorLedger> LedgerAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();

        var rows = await context.OperatorActions
            .OrderBy(row => row.At)
            .ThenBy(row => row.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new OperatorLedger(rows.Select(ToAction));
    }

    public async Task AppendAsync(OperatorAction action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(action);
        action.Validated();

        await using var context = _contexts();

        context.OperatorActions.Add(new OperatorActionRow
        {
            Id = Guid.NewGuid().ToString("N"),
            RowKey = action.RowKey,
            Kind = action.Kind.ToString(),
            Operator = action.Operator,
            At = action.At,
            Reason = action.Reason,
            Field = action.Field,
            OldValue = action.OldValue,
            NewValue = action.NewValue,
            Evidence = action.Evidence,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// A row whose kind is not one this build knows is refused loudly rather than skipped: a history with a decision
    /// silently missing from it would read as if the decision was never made.
    /// </summary>
    private static OperatorAction ToAction(OperatorActionRow row)
    {
        if (!Enum.TryParse<OperatorActionKind>(row.Kind, ignoreCase: false, out var kind) || !Enum.IsDefined(kind))
        {
            throw new InvalidOperationException(
                "Operator action " + row.Id + " has kind '" + row.Kind + "', which this build does not know.");
        }

        return new OperatorAction(row.RowKey, kind, row.Operator, row.At, row.Reason, row.Field, row.OldValue, row.NewValue, row.Evidence);
    }
}
