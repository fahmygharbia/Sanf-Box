using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Email;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>The sent-email log on top of the tool's own database.</summary>
public sealed class EfOutboundEmailLog : IOutboundEmailLog
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfOutboundEmailLog(Func<SanfBoxDbContext> contexts) => _contexts = contexts;

    public async Task RecordAsync(string recipient, string subject, DateTimeOffset sentAt, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);

        await using var context = _contexts();
        context.OutboundEmails.Add(new OutboundEmailRow
        {
            Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            Recipient = recipient,
            Subject = subject ?? string.Empty,
            SentAt = sentAt,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<OutboundEmail?> LatestAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var row = await context.OutboundEmails
            .OrderByDescending(email => email.SentAt)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : new OutboundEmail(row.Recipient, row.Subject, row.SentAt);
    }
}
