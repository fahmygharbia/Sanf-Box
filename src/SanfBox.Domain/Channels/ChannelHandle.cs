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

    public static bool TryCreate(string? input, out ChannelHandle handle, out string? reason)
    {
        handle = default;
        reason = null;

        if (string.IsNullOrWhiteSpace(input))
        {
            reason = "Type a channel name, an @handle, or a t.me link.";
            return false;
        }

        var candidate = Normalize(input);
        if (candidate.Length == 0)
        {
            reason = "That link does not carry a channel name.";
            return false;
        }

        if (input.Trim().Any(char.IsWhiteSpace))
        {
            reason = "A channel name has no spaces in it.";
            return false;
        }

        if (candidate.Length is < 5 or > 32)
        {
            reason = "A channel name is 5 to 32 characters long.";
            return false;
        }

        if (char.IsAsciiDigit(candidate[0]))
        {
            reason = "A channel name cannot start with a digit.";
            return false;
        }

        foreach (var character in candidate)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                reason = "A channel name uses only letters, digits and underscores.";
                return false;
            }
        }

        handle = new ChannelHandle(candidate);
        return true;
    }

    public override string ToString() => "@" + Value;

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

        var builder = new System.Text.StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsAsciiLetterOrDigit(character) || character == '_')
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }
}
