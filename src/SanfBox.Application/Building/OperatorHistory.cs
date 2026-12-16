namespace SanfBox.Application.Building;

/// <summary>
/// Reads the operator history once, and turns every way of not getting it into the same explicit answer: unknown. There
/// is one function for this because there are two callers - the build's summary and the queue route - and a second
/// reading of the same rule is exactly how one of them ends up reporting an empty history as if nothing was decided.
/// </summary>
public static class OperatorHistory
{
    /// <summary>The history, or <see cref="OperatorLookup.Unknown"/>. Never an empty history standing in for a failure.</summary>
    public static async Task<OperatorLookup> ReadAsync(IOperatorLedgerStore? store, CancellationToken cancellationToken)
    {
        if (store is null)
        {
            return OperatorLookup.Unknown;
        }

        try
        {
            return OperatorLookup.From(await store.LedgerAsync(cancellationToken).ConfigureAwait(false));
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            return OperatorLookup.Unknown;
        }
    }
}
