namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// One pilot order as it is stored. The settlement and the refund are columns rather than a second table: they are one each per
/// order, they never change once written, and a buyer's page reads them together with the order every time.
/// </summary>
public sealed class PilotOrderRow
{
    public required string Reference { get; set; }

    public required string AccountId { get; set; }

    public required string DraftId { get; set; }

    public int Version { get; set; }

    public decimal Amount { get; set; }

    public required string Currency { get; set; }

    public DateTimeOffset PlacedAt { get; set; }

    /// <summary>The state's name, stored as text so a reader of the table sees "Confirmed" rather than a number.</summary>
    public required string State { get; set; }

    public string? SettlementReference { get; set; }

    public decimal? SettlementAmount { get; set; }

    public string? SettlementVerifiedBy { get; set; }

    public DateTimeOffset? SettlementVerifiedAt { get; set; }

    public DateTimeOffset? ConfirmedAt { get; set; }

    public DateTimeOffset? RejectedAt { get; set; }

    public string? RejectionReason { get; set; }

    public decimal? RefundAmount { get; set; }

    public string? RefundReason { get; set; }

    public string? RefundedBy { get; set; }

    public DateTimeOffset? RefundedAt { get; set; }

    /// <summary>The buyer's download token: the whole of their identity as far as delivery goes, since the link carries no account.</summary>
    public string? GrantToken { get; set; }

    public DateTimeOffset? GrantIssuedAt { get; set; }

    /// <summary>When the grant was spent. A download happens once, and this is the record of it.</summary>
    public DateTimeOffset? GrantUsedAt { get; set; }

    /// <summary>The built pack the order was sold from: the file the buyer receives is that pack's, not one rebuilt from a catalogue that may have moved.</summary>
    public string? PackId { get; set; }

    /// <summary>The file the buyer paid for, stored as it was written rather than rebuilt when the link opens.</summary>
    public string? DeliveredFileName { get; set; }

    public string? DeliveredFormat { get; set; }

    public byte[]? DeliveredBytes { get; set; }

    public DateTimeOffset? DeliveredAttachedAt { get; set; }
}
