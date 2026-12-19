namespace SanfBox.Domain.Publishing;

/// <summary>
/// What the orders took in, what was given back and what was kept, for one currency. Gross is what a settlement verified and
/// was actually received; a refund is a second number beside it rather than a correction of it, which is why the row keeps
/// both and the difference is computed here instead of being written over the sale.
/// </summary>
public sealed record CurrencyReceipts(string Currency, int Orders, int Confirmed, decimal Gross, decimal Refunded)
{
    public decimal Kept => Gross - Refunded;
}

/// <summary>
/// The receipts of a set of orders, one row per currency. Orders in different currencies are never added together: a total that
/// mixes them is a number with no meaning, and an exchange rate nobody wrote down is not something this can invent.
/// </summary>
public static class OrderReceipts
{
    public static IReadOnlyList<CurrencyReceipts> From(IEnumerable<PilotOrder> orders)
    {
        ArgumentNullException.ThrowIfNull(orders);

        return orders
            .GroupBy(order => order.Currency, StringComparer.Ordinal)
            .Select(group => new CurrencyReceipts(
                group.Key,
                group.Count(),
                group.Count(order => order.State == PilotOrderState.Confirmed),
                // An order that never settled took nothing, whatever it was priced at.
                group.Sum(order => order.Settled?.Amount ?? 0m),
                group.Sum(order => order.GivenBack?.Amount ?? 0m)))
            .OrderBy(row => row.Currency, StringComparer.Ordinal)
            .ToList();
    }
}
