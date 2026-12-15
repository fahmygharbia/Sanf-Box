namespace SanfBox.Application.Email;

/// <summary>
/// How mail leaves the tool. Two kinds, one sending path: SMTP, or an API token provider such as Brevo.
/// </summary>
public enum EmailProviderKind
{
    Smtp,

    ApiToken,
}
