namespace SanfBox.Infrastructure.Persistence;

/// <summary>One published package as it is stored: the link, when it opens and closes, and the payload exactly as published.</summary>
public sealed class PublicationRow
{
    public required string Token { get; set; }

    public required string AccountId { get; set; }

    public required string DraftId { get; set; }

    public int Version { get; set; }

    public DateTimeOffset PublishedAt { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UnpublishedAt { get; set; }

    /// <summary>The access code's hash: the link alone opens nothing, and the table does not hand anybody the way in.</summary>
    public string? CodeHash { get; set; }

    public DateTimeOffset? CodeIssuedAt { get; set; }

    /// <summary>The published payload, stored rather than rebuilt, so what a merchant sees cannot drift from what was published.</summary>
    public required string PayloadJson { get; set; }
}
