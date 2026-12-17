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
    string? RejectionReason = null,
    string? GrantToken = null,
    DateTimeOffset? GrantIssuedAt = null,
    DateTimeOffset? GrantUsedAt = null,
    string? DeliveredFileName = null,
    string? DeliveredFormat = null,
    byte[]? DeliveredBytes = null,
    DateTimeOffset? DeliveredAttachedAt = null,
    string? PackId = null)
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

    public static PilotOrder Place(string accountId, string draftId, int version, decimal amount, string currency, DateTimeOffset now, int sequence, string? packId = null)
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

        return new PilotOrder(ReferenceFor(now, sequence), accountId, draftId, version, amount, currency.Trim().ToUpperInvariant(), now, PackId: packId);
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
    /// Issues the buyer's download token, once. A confirmed order carries one link, and the token is what makes the link work -
    /// there is no account to sign in with, so the token is the whole of the buyer's identity as far as delivery goes.
    /// </summary>
    public PilotOrder IssueGrant(string token, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        if (State != PilotOrderState.Confirmed)
        {
            throw new InvalidOperationException($"Order {Reference} is {State}: only a confirmed order gets a download.");
        }

        if (GrantToken is not null)
        {
            throw new InvalidOperationException($"Order {Reference} already carries a download token: a second one would be a second delivery.");
        }

        return this with { GrantToken = token, GrantIssuedAt = at };
    }

    /// <summary>
    /// Puts the file the buyer paid for on the order. It is written once, by the same writer the console uses, and kept as it was:
    /// a buyer receives what was sold even if the catalogue has moved on since, which is the whole reason the file is stored rather
    /// than rebuilt when the link is opened.
    /// </summary>
    public PilotOrder AttachFile(string fileName, string format, byte[] bytes, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        ArgumentNullException.ThrowIfNull(bytes);
        if (bytes.Length == 0)
        {
            throw new ArgumentException("A delivered file with no bytes is not a delivery.", nameof(bytes));
        }

        if (State != PilotOrderState.Confirmed)
        {
            throw new InvalidOperationException($"Order {Reference} is {State}: only a confirmed order carries a file.");
        }

        if (DeliveredBytes is not null)
        {
            throw new InvalidOperationException($"Order {Reference} already carries its file: replacing it would change what the buyer was promised.");
        }

        return this with
        {
            DeliveredFileName = fileName,
            DeliveredFormat = format,
            DeliveredBytes = bytes,
            DeliveredAttachedAt = at,
        };
    }

    /// <summary>Whether the order can hand over a file at all: the bytes have to be there before a link is worth issuing.</summary>
    public bool HasFile => DeliveredBytes is { Length: > 0 };

    /// <summary>
    /// Whether the buyer's link works at one moment: confirmed, not refunded, inside the window, and never used. One question, asked
    /// in one place, so a route cannot answer it differently from the page that drew the link.
    /// </summary>
    public bool GrantIsOpenAt(DateTimeOffset now) =>
        GrantToken is not null && GrantUsedAt is null && CanDownloadAt(now);

    /// <summary>
    /// Spends the grant. The first successful download is the only one: the order keeps the moment it happened, and a second
    /// attempt is refused rather than quietly served again.
    /// </summary>
    public PilotOrder ConsumeGrant(string token, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        if (GrantToken is null || !string.Equals(GrantToken, token, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Order {Reference} carries no such download token.");
        }

        if (GrantUsedAt is not null)
        {
            throw new InvalidOperationException($"Order {Reference}'s download was used at {GrantUsedAt:O}: a grant is spent once.");
        }

        if (!CanDownloadAt(now))
        {
            throw new InvalidOperationException($"Order {Reference} delivers nothing at {now:O}: it is {State} and its window closed at {DownloadExpiresAt:O}.");
        }

        return this with { GrantUsedAt = now };
    }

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
