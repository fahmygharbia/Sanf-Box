using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Email;
using SanfBox.Infrastructure.Security;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>The email settings and the template, on top of the tool's own database.</summary>
public sealed class EfEmailSettingsStore : IEmailSettingsStore, IEmailTemplateStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly CredentialCipher _cipher;
    private readonly TimeProvider _clock;

    public EfEmailSettingsStore(Func<SanfBoxDbContext> contexts, CredentialCipher cipher, TimeProvider clock)
    {
        _contexts = contexts;
        _cipher = cipher;
        _clock = clock;
    }

    public async Task<IReadOnlyList<EmailSettings>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var rows = await context.EmailProviders.AsNoTracking().OrderBy(row => row.Name).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(ToSettings)];
    }

    public async Task<EmailSettings?> ActiveAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var row = await context.EmailProviders.AsNoTracking().FirstOrDefaultAsync(provider => provider.IsActive, cancellationToken).ConfigureAwait(false);
        return row is null ? null : ToSettings(row);
    }

    public async Task<EmailSettings> SaveAsync(EmailSettingsDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);

        await using var context = _contexts();

        // Only one provider is active at a time: activating one switches the others off.
        var rows = await context.EmailProviders.ToListAsync(cancellationToken).ConfigureAwait(false);
        var row = rows.FirstOrDefault(provider => string.Equals(provider.Name, draft.Name.Trim(), StringComparison.OrdinalIgnoreCase));

        if (row is null)
        {
            row = new EmailProvider
            {
                Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
                Name = draft.Name.Trim(),
                FromAddress = draft.FromAddress.Trim(),
            };
            context.EmailProviders.Add(row);
        }

        row.Kind = draft.Kind;
        row.Host = string.IsNullOrWhiteSpace(draft.Host) ? null : draft.Host.Trim();
        row.Port = draft.Port;
        row.UserName = string.IsNullOrWhiteSpace(draft.UserName) ? null : draft.UserName.Trim();
        row.FromAddress = draft.FromAddress.Trim();
        row.IsActive = draft.IsActive;
        row.UpdatedAt = _clock.GetUtcNow();

        // A null secret means "keep what is stored": the screen never shows it, so it cannot send it back.
        if (!string.IsNullOrWhiteSpace(draft.Secret))
        {
            row.SecretCipher = _cipher.Encrypt(draft.Secret.Trim());
        }

        if (row.IsActive)
        {
            foreach (var other in rows.Where(provider => provider.Id != row.Id))
            {
                other.IsActive = false;
            }
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToSettings(row);
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.EmailProviders.FirstOrDefaultAsync(provider => provider.Id == id, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return false;
        }

        context.EmailProviders.Remove(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<string?> SecretAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.EmailProviders.AsNoTracking().FirstOrDefaultAsync(provider => provider.Id == id, cancellationToken).ConfigureAwait(false);
        return row?.SecretCipher is { Length: > 0 } cipher ? _cipher.Decrypt(cipher) : null;
    }

    public async Task<EmailTemplate> GetAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var row = await context.EmailTemplates.AsNoTracking().FirstOrDefaultAsync(template => template.Name == EmailTemplate.ResetName, cancellationToken).ConfigureAwait(false);
        return row is null ? EmailTemplate.Default : new EmailTemplate(row.Subject, row.Body, row.ButtonLabel);
    }

    public async Task<EmailTemplate> SaveAsync(EmailTemplate template, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);

        await using var context = _contexts();
        var row = await context.EmailTemplates.FirstOrDefaultAsync(entry => entry.Name == EmailTemplate.ResetName, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            row = new EmailTemplateRow { Name = EmailTemplate.ResetName, Subject = template.Subject, Body = template.Body, ButtonLabel = template.ButtonLabel };
            context.EmailTemplates.Add(row);
        }

        row.Subject = template.Subject;
        row.Body = template.Body;
        row.ButtonLabel = template.ButtonLabel;
        row.UpdatedAt = _clock.GetUtcNow();

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return template;
    }

    private static EmailSettings ToSettings(EmailProvider row) =>
        new(
            row.Id,
            row.Kind,
            row.Name,
            row.Host,
            row.Port,
            row.UserName,
            row.FromAddress,
            !string.IsNullOrEmpty(row.SecretCipher),
            row.SecretCipher is { Length: > 0 } ? "…" + row.SecretCipher[^4..] : null,
            row.IsActive,
            row.UpdatedAt);
}
