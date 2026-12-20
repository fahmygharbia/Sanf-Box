namespace SanfBox.Domain.Channels;

/// <summary>
/// A public Telegram channel username, normalised from whatever the person typed: a bare name, an
/// @handle, or any of the t.me URL shapes. Construction goes through <see cref="TryCreate"/> so an
/// invalid handle cannot exist.
/// </summary>
public readonly record struct ChannelHandle
{
    private ChannelHandle(string value) => Value = value;

    public string Value { get; }

    /// <summary>The public web preview, readable with no account and no login.</summary>
    public string PreviewUrl => "https://t.me/s/" + Value;

    public string PublicUrl => "https://t.me/" + Value;

    /// <summary>
    /// A shop is not a channel. A row still needs something to carry its source, and the shop's own
    /// host is the honest value; nothing prints it as a Telegram handle.
    /// </summary>
    public static ChannelHandle ForWebsite(string host)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(host);
        return new ChannelHandle(host.Trim().ToLowerInvariant());
    }

    /// <summary>
    /// What Telegram itself accepts for a username, and nothing more. The Telegram API documents a
    /// username as "A-z (case-insensitive), 0-9 and underscores. Length: 5-32 characters"
    /// (core.telegram.org/method/account.checkUsername): there is no rule about the first character,
    /// so a handle that starts with a digit is a handle like any other and is not refused here.
    /// </summary>
    public static bool TryCreate(string? input, out ChannelHandle handle, out string? reason)
    {
        handle = default;
        reason = null;

        if (string.IsNullOrWhiteSpace(input))
        {
            reason = "اكتب اسم قناة، أو @اسم، أو لينك t.me.";
            return false;
        }

        var typed = input.Trim();

        if (typed.Any(char.IsWhiteSpace))
        {
            reason = "اسم القناة مفيهوش مسافات.";
            return false;
        }

        // An invite link is not a channel name: t.me/+AbCdEf opens a private group's join screen and
        // has no public preview, so reading its text as a handle would look up a channel that is not
        // the one the person meant.
        if (IsInviteLink(typed))
        {
            reason = "ده لينك دعوة لمجموعة خاصة، مش اسم قناة عامة. القناة لازم تكون عامة ومفتوحة للمعاينة.";
            return false;
        }

        var candidate = Normalize(typed);
        if (candidate.Length == 0)
        {
            reason = "اللينك ده مفيهوش اسم قناة.";
            return false;
        }

        if (candidate.Length is < 5 or > 32)
        {
            reason = "اسم القناة من ٥ لـ ٣٢ حرف.";
            return false;
        }

        foreach (var character in candidate)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                reason = "اسم القناة حروف إنجليزي وأرقام وشرطة سفلية بس.";
                return false;
            }
        }

        handle = new ChannelHandle(candidate);
        return true;
    }

    public override string ToString() => "@" + Value;

    private static bool IsInviteLink(string value) =>
        value.Contains("t.me/+", StringComparison.OrdinalIgnoreCase)
        || value.Contains("telegram.me/+", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith('+');

    private static string Normalize(string input)
    {
        var value = input.Trim();

        var marker = value.IndexOf("t.me/", StringComparison.OrdinalIgnoreCase);
        if (marker >= 0)
        {
            value = value[(marker + 5)..];
        }

        value = value.TrimStart('/');

        if (value.StartsWith("s/", StringComparison.OrdinalIgnoreCase))
        {
            value = value[2..];
        }

        var cut = value.IndexOfAny(['?', '#', '/']);
        if (cut >= 0)
        {
            value = value[..cut];
        }

        value = value.TrimStart('@').Trim();

        // Nothing is dropped here. This used to copy only the characters a username may contain and discard the rest, which turned
        // a typed "@my-shop" into "myshop" - a different channel, read and served as if it were the one the person meant - and it
        // made the check in TryCreate that refuses those characters unreachable, because they had already been deleted by the time it
        // ran. Decoration is removed here; what a username may contain is decided there, by refusing, not by rewriting.
        return value.ToLowerInvariant();
    }
}
