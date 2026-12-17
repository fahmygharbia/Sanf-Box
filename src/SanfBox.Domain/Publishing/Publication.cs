namespace SanfBox.Domain.Publishing;

/// <summary>What a published package is doing right now.</summary>
public enum PublicationState
{
    /// <summary>Openable: published, inside its window, and never withdrawn.</summary>
    Live,

    /// <summary>Past its window. The rows are still the rows; the link is not an offer any more.</summary>
    Expired,

    /// <summary>Withdrawn by hand. This wins over the clock: a link somebody took down does not come back when the clock is kind.</summary>
    Unpublished,
}

/// <summary>
/// One published package: a package version made readable by a link, with the two facts that end it - the day it expires and the
/// moment somebody unpublished it.
///
/// Both are checked when the link is read, not when it is made. A link that is only checked at creation is a link that outlives
/// its own withdrawal, and a package is a snapshot of prices: an old one misleads whoever opens it, which is why the window is
/// short and the reading date travels with every row.
/// </summary>
public sealed record Publication(
    string Token,
    string AccountId,
    string DraftId,
    int Version,
    DateTimeOffset PublishedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? UnpublishedAt = null,
    string? CodeHash = null,
    DateTimeOffset? CodeIssuedAt = null)
{
    /// <summary>How long a published package stays openable: the owner's number, decided on 17 December.</summary>
    public static int DefaultExpiryDays => 7;

    public static Publication Publish(string token, string accountId, string draftId, int version, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(draftId);

        return new Publication(token, accountId, draftId, version, now, now.AddDays(DefaultExpiryDays));
    }

    /// <summary>
    /// The alphabet an access code is drawn from: digits and letters that cannot be mistaken for one another when somebody reads one
    /// out or types it on a phone. No zero, no O, no one, no I.
    /// </summary>
    private const string CodeAlphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    /// <summary>How long a code is: eight characters from that alphabet, which is short enough to send in a message and long enough
    /// that guessing is not a strategy.</summary>
    public static int CodeLength => 8;

    /// <summary>
    /// A fresh access code. The link alone opens nothing: the code travels in a separate message, so somebody who forwards the link
    /// has not forwarded the way in.
    /// </summary>
    public static string NewCode()
    {
        var characters = new char[CodeLength];
        for (var index = 0; index < characters.Length; index++)
        {
            characters[index] = CodeAlphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
        }

        return new string(characters);
    }

    /// <summary>The code as it is stored: a hash, so reading the table does not hand somebody the way into a live link.</summary>
    public static string HashCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var bytes = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant()));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    /// <summary>
    /// Whether this code opens the link. One function answers it, compared in constant time so a wrong code cannot be narrowed down
    /// by how long the refusal took. A publication with no code has no way in rather than a default one.
    /// </summary>
    public bool MatchesCode(string? code)
    {
        if (CodeHash is not { Length: > 0 } expected || string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var offered = System.Text.Encoding.UTF8.GetBytes(HashCode(code));
        var stored = System.Text.Encoding.UTF8.GetBytes(expected);
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(offered, stored);
    }

    /// <summary>Issues a code, or replaces the one that was there. A regenerated code kills the old one, because only the hash is kept.</summary>
    public Publication WithCode(string code, DateTimeOffset at)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return this with { CodeHash = HashCode(code), CodeIssuedAt = at };
    }

    /// <summary>Withdraws the link. The record keeps when, because a package somebody took down is a fact about the sale.</summary>
    public Publication Unpublish(DateTimeOffset at) => this with { UnpublishedAt = at };

    /// <summary>The state at one moment. The one function that decides whether a link opens.</summary>
    public PublicationState StateAt(DateTimeOffset now) =>
        UnpublishedAt is not null ? PublicationState.Unpublished
        : now >= ExpiresAt ? PublicationState.Expired
        : PublicationState.Live;
}
