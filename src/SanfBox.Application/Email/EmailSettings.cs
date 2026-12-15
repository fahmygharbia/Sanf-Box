namespace SanfBox.Application.Email;

/// <summary>
/// One way of sending mail, as the admin screen sees it. The secret itself is never part of this: only
/// whether one is stored and its masked tail.
/// </summary>
public sealed record EmailSettings(
    string Id,
    EmailProviderKind Kind,
    string Name,
    string? Host,
    int? Port,
    string? UserName,
    string FromAddress,
    bool HasSecret,
    string? MaskedTail,
    bool IsActive,
    DateTimeOffset UpdatedAt);

/// <summary>What the sender needs to send one message. The body is already rendered from the template.</summary>
public sealed record EmailMessage(string To, string Subject, string Body);

/// <summary>One attempt to send. A failure says why, in words a person can act on.</summary>
public sealed record EmailSendResult(bool Sent, string? Failure);
