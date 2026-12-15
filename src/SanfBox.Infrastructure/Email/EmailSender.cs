using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.Json;
using SanfBox.Application.Email;

namespace SanfBox.Infrastructure.Email;

/// <summary>
/// One sending path for both kinds of provider. SMTP uses the host, port and password that were saved;
/// an API token provider (Brevo) posts to its transactional endpoint with the token. Whichever is
/// configured, the caller sends the same message.
/// </summary>
public sealed class EmailSender : IEmailSender
{
    private const string BrevoEndpoint = "https://api.brevo.com/v3/smtp/email";

    private readonly IEmailSettingsStore _settings;
    private readonly HttpClient _http;

    public EmailSender(IEmailSettingsStore settings, HttpClient http)
    {
        _settings = settings;
        _http = http;
    }

    public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        var active = await _settings.ActiveAsync(cancellationToken).ConfigureAwait(false);
        if (active is null)
        {
            return new EmailSendResult(false, "مفيش إيميل متظبط، فمفيش رسالة بتتبعت.");
        }

        var secret = await _settings.SecretAsync(active.Id, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(secret))
        {
            return new EmailSendResult(false, "الإيميل المتظبط ملوش مفتاح محفوظ.");
        }

        return active.Kind switch
        {
            EmailProviderKind.Smtp => await SendSmtpAsync(active, secret, message, cancellationToken).ConfigureAwait(false),
            EmailProviderKind.ApiToken => await SendTokenAsync(active, secret, message, cancellationToken).ConfigureAwait(false),
            _ => new EmailSendResult(false, "نوع الإيميل ده مش معروف."),
        };
    }

    private static async Task<EmailSendResult> SendSmtpAsync(EmailSettings settings, string password, EmailMessage message, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(settings.Host))
        {
            return new EmailSendResult(false, "السيرفر مش متظبط.");
        }

        using var client = new SmtpClient(settings.Host, settings.Port ?? 587)
        {
            EnableSsl = true,
            DeliveryMethod = SmtpDeliveryMethod.Network,
        };

        if (!string.IsNullOrWhiteSpace(settings.UserName))
        {
            client.Credentials = new NetworkCredential(settings.UserName, password);
        }

        using var mail = new MailMessage(settings.FromAddress, message.To, message.Subject, message.Body) { IsBodyHtml = true };

        try
        {
            await client.SendMailAsync(mail, cancellationToken).ConfigureAwait(false);
            return new EmailSendResult(true, null);
        }
        catch (SmtpException error)
        {
            // The reason is about the configuration, never the message body: a body can hold a link.
            return new EmailSendResult(false, "السيرفر رفض الإرسال: " + error.StatusCode.ToString());
        }
        catch (InvalidOperationException error)
        {
            return new EmailSendResult(false, "إعدادات السيرفر مش مكتملة: " + error.Message);
        }
    }

    private async Task<EmailSendResult> SendTokenAsync(EmailSettings settings, string token, EmailMessage message, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BrevoEndpoint)
        {
            Content = JsonContent.Create(new
            {
                sender = new { email = settings.FromAddress },
                to = new[] { new { email = message.To } },
                subject = message.Subject,
                htmlContent = message.Body,
            }),
        };
        request.Headers.Add("api-key", token);

        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                return new EmailSendResult(true, null);
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return new EmailSendResult(false, "مزوّد الإيميل رد بكود " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ": " + Shorten(body));
        }
        catch (HttpRequestException error)
        {
            return new EmailSendResult(false, "مش قادر أوصل لمزوّد الإيميل: " + error.Message);
        }
    }

    private static string Shorten(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.TryGetProperty("message", out var message) ? message.GetString() ?? "خطأ" : "خطأ";
        }
        catch (JsonException)
        {
            return body.Length > 120 ? body[..120] : body;
        }
    }
}
