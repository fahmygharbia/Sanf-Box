namespace SanfBox.Infrastructure.Persistence;

/// <summary>One email the system actually sent. Written after the provider accepted it, never before.</summary>
public sealed class OutboundEmailRow
{
    public required string Id { get; set; }

    public required string Recipient { get; set; }

    public required string Subject { get; set; }

    public DateTimeOffset SentAt { get; set; }
}
