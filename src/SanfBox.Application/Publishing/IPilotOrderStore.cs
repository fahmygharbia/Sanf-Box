using SanfBox.Domain.Publishing;

namespace SanfBox.Application.Publishing;

/// <summary>
/// Pilot orders as they are kept: one row per sale, with the payment somebody verified and the reversal if there was one. The
/// reference is the key, because a buyer quotes it and an operator looks it up by it.
/// </summary>
public interface IPilotOrderStore
{
    /// <summary>Stores a new order, or replaces one whose state moved. The reference is what identifies it.</summary>
    Task SaveAsync(PilotOrder order, CancellationToken cancellationToken);

    /// <summary>The order with that reference, or null when nothing carries it.</summary>
    Task<PilotOrder?> FindAsync(string reference, CancellationToken cancellationToken);

    /// <summary>
    /// The order a download token belongs to, or null when no order carries it. The buyer has no account, so the token is the only
    /// thing a download request arrives with.
    /// </summary>
    Task<PilotOrder?> FindByGrantAsync(string token, CancellationToken cancellationToken);

    /// <summary>One account's orders, newest first.</summary>
    Task<IReadOnlyList<PilotOrder>> ListAsync(string accountId, CancellationToken cancellationToken);

    /// <summary>
    /// How many orders were placed on a day, across every account. The order's number in that day's sequence is this plus one, and
    /// it is counted across accounts on purpose: a reference is quoted to a person, so two accounts on one day must not both be
    /// able to place "the first order".
    /// </summary>
    Task<int> CountPlacedOnAsync(DateOnly day, CancellationToken cancellationToken);
}
