using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Publishing;
using SanfBox.Domain.Publishing;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>Pilot orders in the product's own database.</summary>
public sealed class EfPilotOrders : IPilotOrderStore
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfPilotOrders(Func<SanfBoxDbContext> contexts) => _contexts = contexts;

    public async Task SaveAsync(PilotOrder order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);

        await using var context = _contexts();

        var row = await context.PilotOrders
            .FirstOrDefaultAsync(candidate => candidate.Reference == order.Reference, cancellationToken)
            .ConfigureAwait(false);

        if (row is not null && !string.Equals(row.AccountId, order.AccountId, StringComparison.Ordinal))
        {
            // The reference is the key, so a save that names somebody else's reference is either a collision or an attempt to move
            // another account's sale. Either way it is refused loudly: the row belongs to the account that placed it, and a store
            // that quietly rewrote it would let one account edit another's order.
            throw new InvalidOperationException(
                $"Order {order.Reference} belongs to another account: a reference is quoted to a person, not shared between accounts.");
        }

        if (row is null)
        {
            row = new PilotOrderRow
            {
                Reference = order.Reference,
                AccountId = order.AccountId,
                DraftId = order.DraftId,
                Currency = order.Currency,
                State = order.State.ToString(),
                PlacedAt = order.PlacedAt,
            };
            context.PilotOrders.Add(row);
        }

        // The state and the evidence are the only things that move after an order is placed; the price and the reference do not.
        row.Version = order.Version;
        row.Amount = order.Amount;
        row.State = order.State.ToString();
        row.SettlementReference = order.Settled?.Reference;
        row.SettlementAmount = order.Settled?.Amount;
        row.SettlementVerifiedBy = order.Settled?.VerifiedBy;
        row.SettlementVerifiedAt = order.Settled?.VerifiedAt;
        row.ConfirmedAt = order.ConfirmedAt;
        row.RejectedAt = order.RejectedAt;
        row.RejectionReason = order.RejectionReason;
        row.RefundAmount = order.GivenBack?.Amount;
        row.RefundReason = order.GivenBack?.Reason;
        row.RefundedBy = order.GivenBack?.RefundedBy;
        row.RefundedAt = order.GivenBack?.RefundedAt;
        row.GrantToken = order.GrantToken;
        row.GrantIssuedAt = order.GrantIssuedAt;
        row.GrantUsedAt = order.GrantUsedAt;
        row.PackId = order.PackId;
        row.DeliveredFileName = order.DeliveredFileName;
        row.DeliveredFormat = order.DeliveredFormat;
        row.DeliveredAttachedAt = order.DeliveredAttachedAt;

        // The bytes are written once and never replaced, so a later save of a moved order does not have to carry them again.
        if (order.DeliveredBytes is { Length: > 0 } delivered)
        {
            row.DeliveredBytes = delivered;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<PilotOrder?> FindAsync(string reference, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reference);

        await using var context = _contexts();

        var row = await context.PilotOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Reference == reference, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToOrder(row);
    }

    public async Task<PilotOrder?> FindByGrantAsync(string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        await using var context = _contexts();

        var row = await context.PilotOrders
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.GrantToken == token, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToOrder(row);
    }

    public async Task<IReadOnlyList<PilotOrder>> ListAsync(string accountId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();

        var rows = await context.PilotOrders
            .AsNoTracking()
            .Where(row => row.AccountId == accountId)
            .OrderByDescending(row => row.PlacedAt)
            .ThenByDescending(row => row.Reference)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(ToOrder).ToList();
    }

    public async Task<int> CountPlacedOnAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var start = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = start.AddDays(1);

        await using var context = _contexts();

        return await context.PilotOrders
            .CountAsync(row => row.PlacedAt >= start && row.PlacedAt < end, cancellationToken)
            .ConfigureAwait(false);
    }

    private static PilotOrder ToOrder(PilotOrderRow row) => new(
        row.Reference,
        row.AccountId,
        row.DraftId,
        row.Version,
        row.Amount,
        row.Currency,
        row.PlacedAt,
        Enum.Parse<PilotOrderState>(row.State),
        row.SettlementReference is null
            ? null
            : new Settlement(row.SettlementReference, row.SettlementAmount ?? 0m, row.SettlementVerifiedBy ?? string.Empty, row.SettlementVerifiedAt ?? row.PlacedAt),
        row.RefundReason is null
            ? null
            : new Refund(row.RefundAmount ?? 0m, row.RefundReason, row.RefundedBy ?? string.Empty, row.RefundedAt ?? row.PlacedAt),
        row.ConfirmedAt,
        row.RejectedAt,
        row.RejectionReason,
        row.GrantToken,
        row.GrantIssuedAt,
        row.GrantUsedAt,
        row.DeliveredFileName,
        row.DeliveredFormat,
        row.DeliveredBytes,
        row.DeliveredAttachedAt,
        row.PackId);
}
