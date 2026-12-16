namespace SanfBox.Application.Building;

/// <summary>
/// What a summary knows about the operator history when it is written. It is a two-way fact, not a list: either the
/// history was read and this is what it says, or it could not be read and the state of a row is <em>unknown</em>.
///
/// The distinction is the whole point. A summary that reports "nothing was decided" because the read failed tells a
/// person the opposite of the truth, and the queue would look clear while decisions exist. Same reasoning as the spend
/// ceiling: an allowance that cannot be established is not a free day.
/// </summary>
public sealed record OperatorLookup(bool Known, OperatorLedger? Ledger)
{
    /// <summary>The history could not be read. Every row's operator state is unknown, not empty.</summary>
    public static OperatorLookup Unknown { get; } = new(false, null);

    /// <summary>The history as it was read. A null ledger means it was read and holds nothing.</summary>
    public static OperatorLookup From(OperatorLedger? ledger) => new(true, ledger);

    /// <summary>One row's state, or null when the history was never established.</summary>
    public OperatorState? StateOf(string rowKey) => Known ? (Ledger?.For(rowKey) ?? OperatorState.None) : null;
}
