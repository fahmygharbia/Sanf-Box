namespace SanfBox.Application.Building;

/// <summary>What a person did to a row. Nothing here is required for a pack to be built: the plan's rule is that the
/// workflow is optional, and a pack of rows with no actions at all is the normal case.</summary>
public enum OperatorActionKind
{
    /// <summary>Looked at a row that was flagged and says it is right as it stands.</summary>
    Approve,

    /// <summary>Replaced one field's value with what the person knows, keeping the reading it replaced.</summary>
    Correct,

    /// <summary>Hid the row from packs: the offer is wrong, duplicated, or not to be sold.</summary>
    Suppress,

    /// <summary>Put back a row that was suppressed.</summary>
    Restore,
}

/// <summary>
/// One recorded decision, with who made it, when, why, and what it replaced. A correction without a reason is not
/// auditable, so the reason is required: the point of the record is that a later reader can see why a number changed
/// rather than only that it did.
/// </summary>
public sealed record OperatorAction(
    string RowKey,
    OperatorActionKind Kind,
    string Operator,
    DateTimeOffset At,
    string Reason,
    string? Field = null,
    string? OldValue = null,
    string? NewValue = null,
    string? Evidence = null)
{
    /// <summary>Refuses the shapes that would leave an audit trail that proves nothing.</summary>
    public OperatorAction Validated()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(RowKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(Operator);
        ArgumentException.ThrowIfNullOrWhiteSpace(Reason);

        if (Kind == OperatorActionKind.Correct)
        {
            if (string.IsNullOrWhiteSpace(Field))
            {
                throw new ArgumentException("a correction names the field it changes", nameof(Field));
            }

            if (string.IsNullOrWhiteSpace(NewValue))
            {
                throw new ArgumentException("a correction says what the value becomes", nameof(NewValue));
            }
        }

        return this;
    }
}

/// <summary>What the actions add up to for one row, as the pack builder reads it.</summary>
public sealed record OperatorState(
    bool Suppressed,
    bool Approved,
    IReadOnlyDictionary<string, string> Corrections)
{
    public static OperatorState None { get; } = new(false, false, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
}

/// <summary>
/// The append-only history of what people did to rows. It keeps every action rather than the latest per field, because
/// the plan asks for the history to be retained: "why is this price 240" is answered by the chain of actions, not by the
/// last one alone.
/// </summary>
public sealed class OperatorLedger
{
    private readonly List<OperatorAction> _actions;

    public OperatorLedger(IEnumerable<OperatorAction>? actions = null)
    {
        _actions = actions is null ? [] : [.. actions.Select(action => action.Validated())];
    }

    public IReadOnlyList<OperatorAction> Actions => _actions;

    /// <summary>Adds one decision to the history and returns the ledger as a new value: history is never rewritten.</summary>
    public OperatorLedger Record(OperatorAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return new OperatorLedger([.. _actions, action.Validated()]);
    }

    /// <summary>Every action on one row, oldest first: the order a person reads to understand it.</summary>
    public IReadOnlyList<OperatorAction> HistoryOf(string rowKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rowKey);
        return [.. _actions.Where(action => string.Equals(action.RowKey, rowKey, StringComparison.Ordinal))];
    }

    /// <summary>
    /// What the history means for one row. A suppression that was later restored is not a suppression; a correction
    /// that was later corrected again is the newer value, and the older one stays in the history.
    /// </summary>
    public OperatorState For(string rowKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rowKey);

        var suppressed = false;
        var approved = false;
        var corrections = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var action in HistoryOf(rowKey))
        {
            switch (action.Kind)
            {
                case OperatorActionKind.Suppress:
                    suppressed = true;
                    break;
                case OperatorActionKind.Restore:
                    suppressed = false;
                    break;
                case OperatorActionKind.Approve:
                    approved = true;
                    break;
                case OperatorActionKind.Correct:
                    corrections[action.Field!] = action.NewValue!;
                    break;
            }
        }

        return new OperatorState(suppressed, approved, corrections);
    }
}
