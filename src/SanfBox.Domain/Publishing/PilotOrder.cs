namespace SanfBox.Domain.Publishing;

/// <summary>Where one pilot order stands.</summary>
public enum PilotOrderState
{
    /// <summary>Placed and waiting for a payment somebody verified by hand. Nothing is downloadable yet.</summary>
    Pending,

    /// <summary>Paid, as far as a person could confirm. The download window opens here.</summary>
    Confirmed,

    /// <summary>Never paid, or the payment could not be found. A rejected order is a fact, not a deletion.</summary>
    Rejected,

    /// <summary>Paid and then given back. The sale stays on the record with what was returned and why.</summary>
    Refunded,
}

/// <summary>
/// A payment a person checked by hand: the reference their bank or wallet showed, the amount they saw, and who did the looking.
/// The system never decides this for itself - there is no gateway in this milestone - so the evidence is the record.
/// </summary>
public sealed record Settlement(string Reference, decimal Amount, string VerifiedBy, DateTimeOffset VerifiedAt);

/// <summary>A reversal: what came back, when, why in the operator's words, and who did it.</summary>
public sealed record Refund(decimal Amount, string Reason, string RefundedBy, DateTimeOffset RefundedAt);

/// <summary>
/// One pilot order: a package version sold once, for one amount, at one reference, with the delivery that follows from it.
///
/// The state moves in one direction and only through a function here: pending becomes confirmed or rejected, and confirmed becomes
/// refunded. A confirmed order cannot be rejected afterwards and a refunded one cannot be confirmed again, because both would
/// rewrite what a buyer was told. The download window is this order's own rule - thirty days from confirmation - and it is not the
/// published sample's seven: one is how long a stranger's link lives, the other is how long a buyer keeps what they paid for.
/// </summary>
public sealed record PilotOrder(
    string Reference,
    string AccountId,
    string DraftId,
    int Version,
    decimal Amount,
    string Currency,
    DateTimeOffset PlacedAt,
    PilotOrderState State = PilotOrderState.Pending,
    Settlement? Settled = null,
    Refund? GivenBack = null,
    DateTimeOffset? ConfirmedAt = null,
    DateTimeOffset? RejectedAt = null,
    string? RejectionReason = null)
{
    /// <summary>How long a buyer keeps a bought package: thirty days from confirmation. Not the sample's window.</summary>
    public static int DownloadWindowDays => 30;

    /// <summary>
    /// The order's reference, built one way so two paths cannot build it differently: the day it was placed and its number in
    /// that day's sequence. A buyer quotes this and an operator finds it, so it carries no amount and no name.
    /// </summary>
    public static string ReferenceFor(DateTimeOffset placedAt, int sequence)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sequence, 1);
        return $"SFB-{placedAt:yyyyMMdd}-{sequence:D4}";
    }

    public static PilotOrder Place(string accountId, string draftId, int version, decimal amount, string currency, DateTimeOffset now, int sequence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(draftId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(version);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(currency);
        if (currency.Trim().Length != 3)
        {
            throw new ArgumentException($"A currency is three letters, and '{currency}' is not one.", nameof(currency));
        }

        return new PilotOrder(ReferenceFor(now, sequence), accountId, draftId, version, amount, currency.Trim().ToUpperInvariant(), now);
    }

    /// <summary>The day a buyer's download stops working. Empty until the order is confirmed, because an unpaid order delivers nothing.</summary>
    public DateTimeOffset? DownloadExpiresAt => ConfirmedAt?.AddDays(DownloadWindowDays);

    /// <summary>
    /// Whether the buyer may download at one moment. The one function that answers it: pending, rejected and refunded orders
    /// deliver nothing, and a confirmed one stops at its own window.
    /// </summary>
    public bool CanDownloadAt(DateTimeOffset now) =>
        State == PilotOrderState.Confirmed && DownloadExpiresAt is { } expires && now < expires;

    /// <summary>
    /// Confirms an order against a payment somebody verified. The amount has to be the amount asked for: a settlement short of the
    /// price is not a sale, and accepting it quietly is how a discount nobody approved gets created.
    /// </summary>
    public PilotOrder Confirm(Settlement settlement, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(settlement);
        if (State != PilotOrderState.Pending)
        {
            throw new InvalidOperationException($"Order {Reference} is {State}: only a pending order can be confirmed.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(settlement.Reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(settlement.VerifiedBy);
        if (settlement.Amount != Amount)
        {
            throw new InvalidOperationException(
                $"Order {Reference} asks for {Amount} {Currency} and the settlement says {settlement.Amount}: a payment that does not match the price is not this order's payment.");
        }

        return this with { State = PilotOrderState.Confirmed, Settled = settlement, ConfirmedAt = at };
    }

    public PilotOrder Reject(string reason, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (State != PilotOrderState.Pending)
        {
            throw new InvalidOperationException($"Order {Reference} is {State}: only a pending order can be rejected.");
        }

        return this with { State = PilotOrderState.Rejected, RejectedAt = at, RejectionReason = reason };
    }

    /// <summary>Gives the money back and keeps the sale on the record: the amount, the moment, the reason and who did it.</summary>
    public PilotOrder GiveBack(decimal amount, string reason, string by, DateTimeOffset at)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentException.ThrowIfNullOrWhiteSpace(by);
        if (State != PilotOrderState.Confirmed)
        {
            throw new InvalidOperationException($"Order {Reference} is {State}: only a confirmed order can be given back.");
        }

        if (amount > Amount)
        {
            throw new InvalidOperationException($"Order {Reference} took {Amount} {Currency} and cannot give back {amount}.");
        }

        return this with { State = PilotOrderState.Refunded, GivenBack = new Refund(amount, reason, by, at) };
    }
}
