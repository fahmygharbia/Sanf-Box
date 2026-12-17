using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Catalogue;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The field freshness side table in the product's database. The write is an upsert for the same reason the cache's is: two
/// readers can record the same offer and field at once, and a query followed by an insert would let both see no row and race
/// on the key.
/// </summary>
internal sealed class EfOfferFieldFreshness : IOfferFieldFreshness
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfOfferFieldFreshness(Func<SanfBoxDbContext> contexts) => _contexts = contexts;

    public async Task<IReadOnlyList<OfferFieldFreshness>> ReadAsync(string offerId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(offerId);
        await using var context = _contexts();

        var rows = await context.OfferFieldFreshness
            .Where(row => row.OfferId == offerId)
            .OrderBy(row => row.Field)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. rows.Select(row => new OfferFieldFreshness(
                row.OfferId,
                row.Field,
                row.LastCheckedAt,
                row.ObservedAt,
                Enum.TryParse<FreshnessState>(row.State, ignoreCase: true, out var state) ? state : FreshnessState.Unknown)),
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

        await using var context = _contexts();
        context.OfferFieldFreshness.Add(new OfferFieldFreshnessRow
        {
            OfferId = state.OfferId,
            Field = state.Field,
            LastCheckedAt = state.LastCheckedAt,
            ObservedAt = state.ObservedAt,
            State = state.State.ToString(),
        });

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException)
        {
            // Another reader inserted the same pair between the update and this insert; its row is the one that exists, so
            // this write becomes the update it would have been.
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
                    .SetProperty(row => row.ObservedAt, state.ObservedAt)
                    .SetProperty(row => row.State, state.State.ToString()),
                cancellationToken)
            .ConfigureAwait(false);

        return affected > 0;
    }
}
