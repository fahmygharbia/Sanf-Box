using System.Security.Cryptography;
using System.Text;
using SanfBox.Application.Email;

namespace SanfBox.Application.Accounts;

/// <summary>What a reset request produced. A missing account and a sent link look the same to the caller.</summary>
public sealed record ResetRequestResult(bool LinkCreated, string? Failure);

/// <summary>What setting a new password produced.</summary>
public enum ResetOutcome
{
    Reset,

    /// <summary>The link is wrong, already used, or past its time.</summary>
    LinkNotValid,

    /// <summary>The new password is too short to accept.</summary>
    PasswordTooShort,
}

/// <summary>
/// The forgotten-password cycle: a link by email for a person, and a cleared password for an admin. The
/// link is a single-use token, stored only as a hash, and it never says whether an email is on the list.
/// </summary>
public sealed class PasswordResetService
{
    private readonly IAccountStore _accounts;
    private readonly IPasswordResetStore _tokens;
    private readonly IPasswordHasher _hasher;
    private readonly IEmailSender _sender;
    private readonly IEmailTemplateStore _templates;
    private readonly AccountsOptions _options;

    public PasswordResetService(
        IAccountStore accounts,
        IPasswordResetStore tokens,
        IPasswordHasher hasher,
        IEmailSender sender,
        IEmailTemplateStore templates,
        AccountsOptions options)
    {
        _accounts = accounts;
        _tokens = tokens;
        _hasher = hasher;
        _sender = sender;
        _templates = templates;
        _options = options;
    }

    /// <summary>
    /// Starts a reset. An email that is not on the list produces no link and no difference in the answer;
    /// a missing sender is reported plainly, because that is about the tool, not about the account.
    /// </summary>
    public async Task<ResetRequestResult> RequestAsync(string? email, string resetLinkBase, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return new ResetRequestResult(false, null);
        }

        var account = await _accounts.FindAsync(email, cancellationToken).ConfigureAwait(false);
        if (account is null || !account.IsActive)
        {
            return new ResetRequestResult(false, null);
        }

        var token = NewToken();
        await _tokens.ClearAsync(account.Id, cancellationToken).ConfigureAwait(false);
        await _tokens
            .CreateAsync(account.Id, Hash(token), now.AddHours(_options.ResetLinkLifetimeHours), cancellationToken)
            .ConfigureAwait(false);

        var template = await _templates.GetAsync(cancellationToken).ConfigureAwait(false);
        var link = resetLinkBase + "?token=" + Uri.EscapeDataString(token);
        var body = template.RenderBody(account.Email, account.Email, link, Hours(_options.ResetLinkLifetimeHours))
            + "<p><a href=\"" + link + "\">" + template.ButtonLabel + "</a></p>";

        var sent = await _sender
            .SendAsync(new EmailMessage(account.Email, template.Subject, body), cancellationToken)
            .ConfigureAwait(false);

        return new ResetRequestResult(true, sent.Sent ? null : sent.Failure ?? "الإيميل ماتبعتش.");
    }

    /// <summary>Sets a new password from a link. The token is spent whether or not the password is accepted.</summary>
    public async Task<ResetOutcome> CompleteAsync(string? token, string? password, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return ResetOutcome.LinkNotValid;
        }

        var accountId = await _tokens.ConsumeAsync(Hash(token), now, cancellationToken).ConfigureAwait(false);
        if (accountId is null)
        {
            return ResetOutcome.LinkNotValid;
        }

        if (string.IsNullOrWhiteSpace(password) || password.Length < _options.MinimumPasswordLength)
        {
            return ResetOutcome.PasswordTooShort;
        }

        await _accounts.SetPasswordAsync(accountId, _hasher.Hash(password), cancellationToken).ConfigureAwait(false);
        await _tokens.ClearAsync(accountId, cancellationToken).ConfigureAwait(false);
        return ResetOutcome.Reset;
    }

    private static string Hours(int hours) => hours == 1 ? "ساعة" : hours.ToString(System.Globalization.CultureInfo.InvariantCulture) + " ساعة";

    private static string NewToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
        .Replace('+', '-')
        .Replace('/', '_')
        .TrimEnd('=');

    private static string Hash(string token) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
