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
    DateTimeOffset? UnpublishedAt = null)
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

    /// <summary>Withdraws the link. The record keeps when, because a package somebody took down is a fact about the sale.</summary>
    public Publication Unpublish(DateTimeOffset at) => this with { UnpublishedAt = at };

    /// <summary>The state at one moment. The one function that decides whether a link opens.</summary>
    public PublicationState StateAt(DateTimeOffset now) =>
        UnpublishedAt is not null ? PublicationState.Unpublished
        : now >= ExpiresAt ? PublicationState.Expired
        : PublicationState.Live;
}
