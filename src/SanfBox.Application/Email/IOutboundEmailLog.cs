namespace SanfBox.Application.Email;

/// <summary>One email that actually left the system. A refused send leaves no row.</summary>
public sealed record OutboundEmail(string Recipient, string Subject, DateTimeOffset SentAt);

/// <summary>
/// The record of what went out, so the settings screen can say plainly which email left last and when
/// instead of guessing from a reset token that may never have reached anyone.
/// </summary>
public interface IOutboundEmailLog
{
    Task RecordAsync(string recipient, string subject, DateTimeOffset sentAt, CancellationToken cancellationToken);

    /// <summary>The newest email that left, or null while none has.</summary>
    Task<OutboundEmail?> LatestAsync(CancellationToken cancellationToken);
}
