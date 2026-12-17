using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Catalogue;

/// <summary>
/// How fresh one field of one offer is. The plan asks for field granularity - price, stock, minimum order, carton quantity
/// and tier each refreshed on their own - because a price read an hour ago and a stock figure read last week are different
/// facts, and one date for the whole row would make the fresh one look as old as the stale one.
///
/// <paramref name="State"/> is what the caller may present, and it is computed when the row is read - from the timestamps, the
/// freshness policy and the clock - rather than stored. A stored answer would go on saying Fresh after the window it was
/// written in had passed, which is the one direction this must never fail in. A field with no row is Unknown, which is not the
/// same as stale: unknown means the offer states no reading for that field - nothing was recorded for it, or the offer itself
/// carries no value there - while stale means something was read and is now old.
/// </summary>
public sealed record OfferFieldFreshness(
    string OfferId,
    string Field,
    DateTimeOffset LastCheckedAt,
    DateTimeOffset? ObservedAt,
    FreshnessState State);

/// <summary>
/// The side table of field freshness: one row per offer and field, keyed on both, and no row meaning unknown. It is a side
/// table rather than columns on the offer so a field can be added without a migration per field, and so the row that carries
/// the offer's own facts stays as it is.
/// </summary>
public interface IOfferFieldFreshness
{
    /// <summary>
    /// Every field state recorded for this offer. Empty means the offer states no reading for any of its fields; the caller has
    /// already resolved the offer, so an empty list is about the fields, not about whether the offer exists.
    /// </summary>
    Task<IReadOnlyList<OfferFieldFreshness>> ReadAsync(string offerId, CancellationToken cancellationToken);

    /// <summary>
    /// Records one field's state, replacing the previous one for the same offer and field: there is one row per pair, and a
    /// later reading supersedes an earlier one rather than sitting beside it.
    /// </summary>
    Task RecordAsync(OfferFieldFreshness state, CancellationToken cancellationToken);
}
