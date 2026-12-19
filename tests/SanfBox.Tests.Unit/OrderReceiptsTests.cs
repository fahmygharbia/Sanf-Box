using SanfBox.Domain.Publishing;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The receipts a set of orders produces: gross and refunded are two numbers, kept is their difference, and two currencies are
/// two rows rather than one total nobody could defend.
/// </summary>
public sealed class OrderReceiptsTests
{
    private static readonly DateTimeOffset Placed = new(2026, 12, 17, 9, 0, 0, TimeSpan.FromHours(2));

    [Fact]
    public void Gross_refunded_and_kept_are_three_numbers_and_an_unsettled_order_takes_nothing()
    {
        var orders = new[]
        {
            Settled(1, 4200m, "EGP"),
            GivenBack(Settled(2, 4200m, "EGP"), 1000m),
            // Priced and never settled: it took nothing, so it must not appear in the gross.
            PilotOrder.Place("owner", "draft-3", 1, 5000m, "EGP", Placed, 3),
        };

        var receipts = OrderReceipts.From(orders);

        var egp = Assert.Single(receipts);
        Assert.Equal("EGP", egp.Currency);
        Assert.Equal(3, egp.Orders);
        Assert.Equal(1, egp.Confirmed);
        Assert.Equal(8400m, egp.Gross);
        Assert.Equal(1000m, egp.Refunded);
        Assert.Equal(7400m, egp.Kept);
    }

    [Fact]
    public void Two_currencies_are_two_rows_rather_than_one_total()
    {
        var receipts = OrderReceipts.From(new[]
        {
            Settled(1, 4200m, "EGP"),
            Settled(2, 100m, "USD"),
        });

        Assert.Equal(2, receipts.Count);
        Assert.Equal(["EGP", "USD"], receipts.Select(row => row.Currency).ToArray());
        Assert.Equal(4200m, receipts[0].Gross);
        Assert.Equal(100m, receipts[1].Gross);
    }

    private static PilotOrder Settled(int sequence, decimal amount, string currency) =>
        PilotOrder
            .Place("owner", "draft-" + sequence.ToString(System.Globalization.CultureInfo.InvariantCulture), 1, amount, currency, Placed, sequence)
            .Confirm(new Settlement("bank-" + sequence.ToString(System.Globalization.CultureInfo.InvariantCulture), amount, "operator", Placed), Placed);

    private static PilotOrder GivenBack(PilotOrder order, decimal amount) =>
        order.GiveBack(amount, "buyer changed their mind", "operator", Placed.AddDays(1));
}
