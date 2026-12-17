using SanfBox.Domain.Publishing;

namespace SanfBox.Application.Publishing;

/// <summary>
/// Published packages, kept with the payload they were published with. The payload is stored as it was written rather than rebuilt
/// when somebody opens the link: a published package is a snapshot of prices read on a day, and a link that recomputed itself from
/// a catalogue that has moved on would show a merchant numbers we never published.
/// </summary>
public interface IPublicationStore
{
    /// <summary>Stores one publication with its payload. The token is the link.</summary>
    Task SaveAsync(Publication publication, string payloadJson, CancellationToken cancellationToken);

    /// <summary>The publication and its payload, or null when the token names nothing.</summary>
    Task<(Publication Publication, string PayloadJson)?> FindAsync(string token, CancellationToken cancellationToken);

    /// <summary>
    /// Withdraws the link, scoped to the account that published it. Answers false when the token is not that account's, so a wrong
    /// account cannot unpublish somebody else's package.
    /// </summary>
    Task<bool> UnpublishAsync(string token, string accountId, DateTimeOffset at, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces the access code, scoped to the account that published it. The old code stops working because only its hash was kept
    /// and this overwrites it. Answers false when the token is not that account's.
    /// </summary>
    Task<bool> ReplaceCodeAsync(string token, string accountId, string codeHash, DateTimeOffset at, CancellationToken cancellationToken);
}
