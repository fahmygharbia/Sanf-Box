using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Refresh;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The field freshness side table in the product's database. Two things matter here and both are about time rather than
/// storage: the state is computed when the row is read, from the timestamps and the policy and the clock, because a stored
/// answer would go on saying Fresh long after the reading it describes went stale; and the write is an upsert, because two
/// readers can record the same offer and field at once and a query followed by an insert would let both see no row and race
/// on the key.
/// </summary>
internal sealed class EfOfferFieldFreshness : IOfferFieldFreshness
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly FreshnessPolicy _policy;
    private readonly TimeProvider _clock;

    /// <summary>Test seam: awaited between finding no row and inserting, so a race test can hold two writers at the one point
    /// where the conflict is possible.</summary>
    internal Func<CancellationToken, Task>? AfterUpdateWithoutRow { get; init; }

    /// <summary>How many inserts lost the race on the key and were turned into an update. Proves the conflict path ran.</summary>
    internal int Conflicts { get; private set; }

    public EfOfferFieldFreshness(Func<SanfBoxDbContext> contexts, FreshnessPolicy policy, TimeProvider clock)
    {
        _contexts = contexts;
        _policy = policy;
        _clock = clock;
    }

    public async Task<IReadOnlyList<OfferFieldFreshness>> ReadAsync(string offerId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(offerId);
        await using var context = _contexts();

        var rows = await context.OfferFieldFreshness
            .Where(row => row.OfferId == offerId)
            .OrderBy(row => row.Field)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // Computed here, not read from a column: a value observed outside the fresh window is stale however recently the row
        // was written, and one outside both windows is expired. No observation at all is Unknown.
        var now = _clock.GetUtcNow();

        return
        [
            .. rows.Select(row => new OfferFieldFreshness(
                row.OfferId,
                row.Field,
                row.LastCheckedAt,
                row.ObservedAt,
                row.ObservedAt is { } observedAt ? _policy.Of(observedAt, now) : FreshnessState.Unknown)),
        ];
    }

    public async Task RecordAsync(OfferFieldFreshness state, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentException.ThrowIfNullOrWhiteSpace(state.OfferId);
        ArgumentException.ThrowIfNullOrWhiteSpace(state.Field);

        if (await UpdateAsync(state, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        if (AfterUpdateWithoutRow is not null)
        {
            await AfterUpdateWithoutRow(cancellationToken).ConfigureAwait(false);
        }

        await using var context = _contexts();
        context.OfferFieldFreshness.Add(new OfferFieldFreshnessRow
        {
            OfferId = state.OfferId,
            Field = state.Field,
            LastCheckedAt = state.LastCheckedAt,
            ObservedAt = state.ObservedAt,
        });

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Another reader inserted the same pair between the update and this insert; its row is the one that exists, so
            // this write becomes the update it would have been.
            Conflicts++;
            context.ChangeTracker.Clear();

            if (!await UpdateAsync(state, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }
        }
    }

    private async Task<bool> UpdateAsync(OfferFieldFreshness state, CancellationToken cancellationToken)
    {
        await using var context = _contexts();

        var affected = await context.OfferFieldFreshness
            .Where(row => row.OfferId == state.OfferId && row.Field == state.Field)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(row => row.LastCheckedAt, state.LastCheckedAt)
                    .SetProperty(row => row.ObservedAt, state.ObservedAt),
                cancellationToken)
            .ConfigureAwait(false);

        return affected > 0;
    }
}
