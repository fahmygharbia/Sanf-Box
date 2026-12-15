namespace SanfBox.Application.Email;

/// <summary>One sending path, whichever kind of provider is configured.</summary>
public interface IEmailSender
{
    Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken);
}
