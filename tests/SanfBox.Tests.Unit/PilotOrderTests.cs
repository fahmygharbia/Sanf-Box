using SanfBox.Domain.Publishing;
namespace SanfBox.Tests.Unit;

/// <summary>
/// The one pilot order, and the rules that keep it honest: a payment that has to match the price, a state that only moves forward,
/// and a download window that belongs to the order rather than to the sample's link.
/// </summary>
public sealed class PilotOrderTests
{
    private static readonly DateTimeOffset Placed = new(2026, 12, 17, 12, 0, 0, TimeSpan.FromHours(2));

    private static PilotOrder Place() =>
        PilotOrder.Place("account-1", "draft-1", 3, 4200m, "egp", Placed, 1);

    [Fact]
    public void The_reference_carries_the_day_and_the_number_and_nothing_else()
    {
        Assert.Equal("SFB-20261217-0001", Place().Reference);
        Assert.Equal("SFB-20261217-0042", PilotOrder.ReferenceFor(Placed, 42));
    }

    [Fact]
    public void A_reference_is_unique_per_number_and_two_orders_are_not_the_same_order()
    {
        var first = Place();
        var second = PilotOrder.Place("account-1", "draft-1", 3, 4200m, "EGP", Placed, 2);

        Assert.NotEqual(first.Reference, second.Reference);
        Assert.Throws<ArgumentOutOfRangeException>(() => PilotOrder.ReferenceFor(Placed, 0));
    }

    [Fact]
    public void A_currency_is_three_letters_or_the_order_is_refused()
    {
        Assert.Equal("EGP", Place().Currency);
        Assert.Throws<ArgumentException>(() => PilotOrder.Place("a", "d", 1, 10m, "EG", Placed, 1));
    }

    [Fact]
    public void An_order_that_is_only_placed_delivers_nothing()
    {
        var order = Place();

        Assert.Equal(PilotOrderState.Pending, order.State);
        Assert.Null(order.DownloadExpiresAt);
        Assert.False(order.CanDownloadAt(Placed));
    }

    [Fact]
    public void A_settlement_that_is_not_the_price_does_not_confirm_the_order()
    {
        var order = Place();

        var wrong = new Settlement("bank-7781", 4000m, "operator@sanfbox", Placed.AddHours(1));
        var message = Assert.Throws<InvalidOperationException>(() => order.Confirm(wrong, Placed.AddHours(1)));

        Assert.Contains("does not match the price", message.Message);
        Assert.Equal(PilotOrderState.Pending, order.State);
    }

    [Fact]
    public void A_settlement_with_no_reference_or_nobody_who_checked_it_confirms_nothing()
    {
        var order = Place();

        Assert.Throws<ArgumentException>(() => order.Confirm(new Settlement(" ", 4200m, "operator", Placed), Placed));
        Assert.Throws<ArgumentException>(() => order.Confirm(new Settlement("bank-7781", 4200m, "", Placed), Placed));
    }

    [Fact]
    public void A_confirmed_order_keeps_the_evidence_and_opens_the_download_window_at_thirty_days()
    {
        var paid = Placed.AddHours(2);
        var order = Place().Confirm(new Settlement("bank-7781", 4200m, "operator@sanfbox", paid), paid);

        Assert.Equal(PilotOrderState.Confirmed, order.State);
        Assert.Equal("bank-7781", order.Settled!.Reference);
        Assert.Equal(4200m, order.Settled.Amount);
        Assert.Equal(paid.AddDays(30), order.DownloadExpiresAt);
        Assert.True(order.CanDownloadAt(paid));
        Assert.True(order.CanDownloadAt(paid.AddDays(29)));
        Assert.False(order.CanDownloadAt(paid.AddDays(30)));
    }

    [Fact]
    public void The_bought_packages_window_is_not_the_samples_window()
    {
        // Two rules that look like one number and are not: the published sample's link lives seven days, the buyer keeps what
        // they paid for thirty. A change to either must not move the other, so each is asked of its own type.
        Assert.Equal(7, Publication.DefaultExpiryDays);
        Assert.Equal(30, PilotOrder.DownloadWindowDays);
    }

    [Fact]
    public void A_confirmed_order_cannot_be_confirmed_or_rejected_a_second_time()
    {
        var order = Place().Confirm(new Settlement("bank-7781", 4200m, "operator", Placed), Placed);

        Assert.Throws<InvalidOperationException>(() => order.Confirm(new Settlement("bank-9999", 4200m, "operator", Placed), Placed));
        Assert.Throws<InvalidOperationException>(() => order.Reject("no payment found", Placed));
    }

    [Fact]
    public void Giving_back_records_the_amount_the_reason_and_who_did_it_and_stops_delivery()
    {
        var order = Place().Confirm(new Settlement("bank-7781", 4200m, "operator", Placed), Placed);
        var givenBack = order.GiveBack(4200m, "buyer changed their mind", "operator@sanfbox", Placed.AddDays(1));

        Assert.Equal(PilotOrderState.Refunded, givenBack.State);
        Assert.Equal(4200m, givenBack.GivenBack!.Amount);
        Assert.Equal("buyer changed their mind", givenBack.GivenBack.Reason);
        Assert.Equal("operator@sanfbox", givenBack.GivenBack.RefundedBy);
        Assert.Equal(Placed.AddDays(1), givenBack.GivenBack.RefundedAt);
        Assert.False(givenBack.CanDownloadAt(Placed.AddDays(2)));
        // The sale is still on the record: giving money back does not erase what happened.
        Assert.Equal("bank-7781", givenBack.Settled!.Reference);
        // And the gross is still the gross: a refund is a second number beside it, never a correction of it. Gross receipts
        // are reported separately from refunds, so an implementation that refunded by rewriting the amount would leave
        // every report agreeing with itself and wrong.
        Assert.Equal(4200m, givenBack.Amount);
    }

    [Fact]
    public void A_part_refund_records_what_was_given_back_and_leaves_the_gross_alone()
    {
        var order = Place().Confirm(new Settlement("bank-7781", 4200m, "operator", Placed), Placed);

        var part = order.GiveBack(1000m, "one carton arrived damaged", "operator@sanfbox", Placed.AddDays(1));

        Assert.Equal(4200m, part.Amount);
        Assert.Equal(1000m, part.GivenBack!.Amount);
        Assert.Equal(PilotOrderState.Refunded, part.State);
    }

    [Fact]
    public void An_unpaid_order_cannot_be_given_back_and_a_refund_cannot_exceed_the_price()
    {
        var order = Place();
        Assert.Throws<InvalidOperationException>(() => order.GiveBack(4200m, "mistake", "operator", Placed));

        var paid = order.Confirm(new Settlement("bank-7781", 4200m, "operator", Placed), Placed);
        Assert.Throws<InvalidOperationException>(() => paid.GiveBack(5000m, "too much", "operator", Placed));
        Assert.Throws<ArgumentException>(() => paid.GiveBack(4200m, " ", "operator", Placed));
    }

    [Fact]
    public void A_rejected_order_says_why_and_never_delivers()
    {
        var order = Place().Reject("the reference did not appear on any statement", Placed.AddDays(1));

        Assert.Equal(PilotOrderState.Rejected, order.State);
        Assert.Equal("the reference did not appear on any statement", order.RejectionReason);
        Assert.False(order.CanDownloadAt(Placed.AddDays(1)));
        Assert.Throws<InvalidOperationException>(() => order.Confirm(new Settlement("bank-7781", 4200m, "operator", Placed), Placed));
    }
}

/// <summary>
/// The buyer's download: one token, issued once, spent once, and dead the moment the money goes back. There is no account behind
/// the link, so these rules are the whole of delivery.
/// </summary>
public sealed class PilotOrderGrantTests
{
    private static readonly DateTimeOffset Placed = new(2026, 12, 17, 12, 0, 0, TimeSpan.FromHours(2));

    private static PilotOrder Paid()
    {
        var order = PilotOrder.Place("account-1", "draft-1", 3, 4200m, "EGP", Placed, 1);
        var at = Placed.AddHours(1);
        return order.Confirm(new Settlement("bank-7781", 4200m, "operator", at), at);
    }

    [Fact]
    public void An_unpaid_order_gets_no_download()
    {
        var order = PilotOrder.Place("account-1", "draft-1", 3, 4200m, "EGP", Placed, 1);

        Assert.Throws<InvalidOperationException>(() => order.IssueGrant("token-1", Placed));
        Assert.False(order.GrantIsOpenAt(Placed));
    }

    [Fact]
    public void ATokenIsIssuedOnceAndWorksOnce()
    {
        var paid = Paid();
        var issued = paid.IssueGrant("token-1", Placed.AddHours(1));

        Assert.Equal("token-1", issued.GrantToken);
        Assert.True(issued.GrantIsOpenAt(Placed.AddHours(2)));
        Assert.Throws<InvalidOperationException>(() => issued.IssueGrant("token-2", Placed.AddHours(2)));

        var used = issued.ConsumeGrant("token-1", Placed.AddHours(2));
        Assert.Equal(Placed.AddHours(2), used.GrantUsedAt);
        Assert.False(used.GrantIsOpenAt(Placed.AddHours(3)));
        Assert.Throws<InvalidOperationException>(() => used.ConsumeGrant("token-1", Placed.AddHours(3)));
    }

    [Fact]
    public void ATokenThatIsNotThisOrdersIsRefused()
    {
        var issued = Paid().IssueGrant("token-1", Placed.AddHours(1));

        Assert.Throws<InvalidOperationException>(() => issued.ConsumeGrant("token-2", Placed.AddHours(2)));
    }

    [Fact]
    public void TheLinkDiesAtTheWindowAndOnAGivingBack()
    {
        var issued = Paid().IssueGrant("token-1", Placed.AddHours(1));

        // The window is thirty days from confirmation, and the day after it the link delivers nothing.
        var closed = issued.ConfirmedAt!.Value.AddDays(31);
        Assert.False(issued.GrantIsOpenAt(closed));
        Assert.Throws<InvalidOperationException>(() => issued.ConsumeGrant("token-1", closed));

        var givenBack = issued.GiveBack(4200m, "buyer changed their mind", "operator", Placed.AddDays(1));
        Assert.False(givenBack.GrantIsOpenAt(Placed.AddDays(2)));
        Assert.Throws<InvalidOperationException>(() => givenBack.ConsumeGrant("token-1", Placed.AddDays(2)));
    }
}

/// <summary>
/// The file the buyer paid for: written once, kept as it was, and never replaced. A delivery that could be swapped after the sale
/// would not be a delivery of what was sold.
/// </summary>
public sealed class PilotOrderFileTests
{
    private static readonly DateTimeOffset Placed = new(2026, 12, 17, 12, 0, 0, TimeSpan.FromHours(2));

    private static PilotOrder Paid()
    {
        var at = Placed.AddHours(1);
        return PilotOrder.Place("account-1", "draft-1", 3, 4200m, "EGP", Placed, 1)
            .Confirm(new Settlement("bank-7781", 4200m, "operator", at), at);
    }

    [Fact]
    public void An_unpaid_order_carries_no_file()
    {
        var order = PilotOrder.Place("account-1", "draft-1", 3, 4200m, "EGP", Placed, 1);

        Assert.False(order.HasFile);
        Assert.Throws<InvalidOperationException>(() => order.AttachFile("p.xlsx", "xlsx", [1, 2], Placed));
    }

    [Fact]
    public void TheFileIsKeptAndCannotBeReplacedAfterwards()
    {
        var paid = Paid();
        var attached = paid.AttachFile("package.xlsx", "xlsx", [1, 2, 3], Placed.AddHours(1));

        Assert.True(attached.HasFile);
        Assert.Equal("package.xlsx", attached.DeliveredFileName);
        Assert.Equal(new byte[] { 1, 2, 3 }, attached.DeliveredBytes);
        Assert.Throws<InvalidOperationException>(() => attached.AttachFile("other.xlsx", "xlsx", [9], Placed.AddHours(2)));
    }

    [Fact]
    public void AFileWithNoBytesIsNotADelivery()
    {
        var paid = Paid();

        Assert.Throws<ArgumentException>(() => paid.AttachFile("package.xlsx", "xlsx", [], Placed));
        Assert.Throws<ArgumentException>(() => paid.AttachFile(" ", "xlsx", [1], Placed));
    }
}
