namespace SanfBox.Application.Email;

/// <summary>The one template the reset mail uses. Missing means the default, not an empty mail.</summary>
public interface IEmailTemplateStore
{
    Task<EmailTemplate> GetAsync(CancellationToken cancellationToken);

    Task<EmailTemplate> SaveAsync(EmailTemplate template, CancellationToken cancellationToken);
}
