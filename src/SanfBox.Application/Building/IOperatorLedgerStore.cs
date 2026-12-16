namespace SanfBox.Application.Building;

/// <summary>
/// Where the history of what people decided about rows lives, so a restart keeps it. The plan asks for the history to
/// be retained and for an override to be checkable, and neither is true of a list in memory.
/// </summary>
public interface IOperatorLedgerStore
{
    /// <summary>Every action on one row, oldest first.</summary>
    Task<IReadOnlyList<OperatorAction>> HistoryAsync(string rowKey, CancellationToken cancellationToken);

    /// <summary>The whole history, so a queue can be read across rows.</summary>
    Task<OperatorLedger> LedgerAsync(CancellationToken cancellationToken);

    /// <summary>Appends one decision. The action is validated first, so a record that proves nothing is never stored.</summary>
    Task AppendAsync(OperatorAction action, CancellationToken cancellationToken);
}
