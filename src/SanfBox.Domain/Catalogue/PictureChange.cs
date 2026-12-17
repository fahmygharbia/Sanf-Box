namespace SanfBox.Domain.Catalogue;

/// <summary>What a build should do about a product's picture.</summary>
public enum PictureDecision
{
    /// <summary>Fetch it: nothing is kept, or what is kept came from a different address.</summary>
    Fetch,

    /// <summary>Use what is kept: the address is the one the kept bytes came from.</summary>
    Reuse,
}

/// <summary>
/// Whether a picture has to be fetched again, decided from the source's own signal rather than from the bytes.
///
/// The owner's reason for keeping pictures at all was the cost of pulling them: "so we do not keep pulling it for nothing and
/// at full cost". A hash of the bytes can only be taken after the download, which is the cost being removed, so the signal has
/// to be something the reading already carries - and it does: the picture's address. A source that changes a product's picture
/// publishes it at a new address (a Telegram photo's file link changes with the photo, a shop's image link changes when the shop
/// replaces the image), so the same address means the same picture and a different address means fetch it again.
///
/// The limit this accepts, recorded rather than hidden: a source that serves different bytes at the same address would not be
/// noticed until the address changed. Nothing in these sources does that today.
/// </summary>
public static class PictureChange
{
    /// <summary>What to do with a picture whose kept address is <paramref name="keptUrl"/> and whose reading now says <paramref name="incomingUrl"/>.</summary>
    public static PictureDecision For(string? keptUrl, string incomingUrl)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(incomingUrl);

        if (string.IsNullOrWhiteSpace(keptUrl))
        {
            return PictureDecision.Fetch;
        }

        // Addresses are compared exactly: a path is case-sensitive, and a different spelling of an address is a different
        // address until the source says otherwise. Trimming only removes what a page's own whitespace added.
        return string.Equals(keptUrl.Trim(), incomingUrl.Trim(), StringComparison.Ordinal)
            ? PictureDecision.Reuse
            : PictureDecision.Fetch;
    }
}
