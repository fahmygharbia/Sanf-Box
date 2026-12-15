namespace SanfBox.Application.Email;

/// <summary>
/// Every send goes through here, so what left the system is written down once, in one place, whatever
/// asked for it. The log is written only after the provider accepted the message.
/// </summary>
public sealed class LoggedEmailSender : IEmailSender
{
    private readonly IEmailSender _inner;
    private readonly IOutboundEmailLog _log;
    private readonly TimeProvider _time;

    public LoggedEmailSender(IEmailSender inner, IOutboundEmailLog log, TimeProvider time)
    {
        _inner = inner;
        _log = log;
        _time = time;
    }

    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var result = await _inner.SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (result.Sent)
        {
            await _log
                .RecordAsync(message.To, message.Subject, _time.GetUtcNow(), cancellationToken)
                .ConfigureAwait(false);
        }

        return result;
    }
}
