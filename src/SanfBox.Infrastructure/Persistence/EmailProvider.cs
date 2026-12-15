using SanfBox.Application.Email;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>One way of sending mail, with its secret stored encrypted like the provider keys.</summary>
public sealed class EmailProvider
{
    public required string Id { get; set; }

    public EmailProviderKind Kind { get; set; }

    public required string Name { get; set; }

    public string? Host { get; set; }

    public int? Port { get; set; }

    public string? UserName { get; set; }

    /// <summary>Encrypted. A row with no secret is a provider that cannot send yet.</summary>
    public string? SecretCipher { get; set; }

    public required string FromAddress { get; set; }

    public bool IsActive { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>The reset email, as an admin edited it last.</summary>
public sealed class EmailTemplateRow
{
    public required string Name { get; set; }

    public required string Subject { get; set; }

    public required string Body { get; set; }

    public required string ButtonLabel { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
