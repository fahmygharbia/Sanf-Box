namespace SanfBox.Domain.Channels;

/// <summary>
/// Turns a stored contact into a link, and only ever from a value a page actually printed. Nothing is composed from a
/// supplier's name, its id, or a guessed pattern: a value that is not a number produces no link rather than a broken one.
///
/// WhatsApp wants the digits alone - no plus, no spaces, no leading zero - so a number written the way the page printed it
/// still opens the right chat. The trunk zero is the case that bites: a line printed as 01278706667 is the same line as
/// +201278706667, and passing the printed form through untouched opens nothing. The extraction that produced these values
/// reads Egyptian numbers, so the trunk rule here is Egypt's: a leading zero is replaced by the country code.
/// </summary>
public static class ContactLink
{
    private const string EgyptCountryCode = "20";

    /// <summary>The number as WhatsApp wants it, or null when the value is not a number at all.</summary>
    public static string? Digits(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var digits = new string([.. value.Where(char.IsAsciiDigit)]);
        if (digits.Length == 0)
        {
            return null;
        }

        // 00 is the international prefix written out: 0020... is +20...
        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }
        else if (digits.StartsWith('0'))
        {
            // A trunk zero is not part of the international number.
            digits = EgyptCountryCode + digits[1..];
        }

        // Anything shorter than a country code plus a subscriber number cannot be a line, and a link to it would be worse
        // than no link: it would open a chat with a stranger.
        return digits.Length < 8 ? null : digits;
    }

    /// <summary>A wa.me link for a stored number, or null when there is no number to link to.</summary>
    public static string? WhatsApp(string? value)
    {
        var digits = Digits(value);
        return digits is null ? null : "https://wa.me/" + digits;
    }

    /// <summary>
    /// The link a stored contact opens with the words already in it, so a message can be written here rather than only
    /// copied. WhatsApp takes them in <c>text</c>, a mail takes them in <c>body</c>; a website is not a message box and
    /// produces no compose link at all. The words are the person's own - nothing is added to them, not a greeting and not a
    /// signature - and a blank message is no compose link either, because the plain link already opens the chat to type in.
    /// </summary>
    public static string? Compose(SupplierContact contact, string? message)
    {
        ArgumentNullException.ThrowIfNull(contact);

        if (string.IsNullOrWhiteSpace(message))
        {
            return null;
        }

        var link = For(contact);
        if (link is null)
        {
            return null;
        }

        // One encoding for the words, so a newline, an ampersand or a question mark in a person's message cannot end the
        // link early or turn the rest of it into something else.
        var words = Uri.EscapeDataString(message.Trim());

        return contact.Kind switch
        {
            ContactKind.Phone or ContactKind.WhatsApp => link + "?text=" + words,
            ContactKind.Email => link + "?body=" + words,
            _ => null,
        };
    }

    /// <summary>A mailto link for a stored address, or null when the value is not an address.</summary>
    public static string? Email(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var address = value.Trim();
        var at = address.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at == address.Length - 1)
        {
            return null;
        }

        // One @, a dot after it, and nothing that would break the link: anything else is not an address we can open.
        if (address.IndexOf('@', at + 1) >= 0 || address[at..].IndexOf('.', StringComparison.Ordinal) < 0)
        {
            return null;
        }

        if (address.Any(character => char.IsWhiteSpace(character) || character is '?' or '#' or '&'))
        {
            return null;
        }

        return "mailto:" + address;
    }

    /// <summary>
    /// The link a stored contact opens, which is the whole point of storing the kind beside the value: a phone is a
    /// WhatsApp link, an address is a mailto, a website is itself, and anything else opens nothing.
    /// </summary>
    public static string? For(SupplierContact contact)
    {
        ArgumentNullException.ThrowIfNull(contact);

        return contact.Kind switch
        {
            ContactKind.Phone or ContactKind.WhatsApp => WhatsApp(contact.Value),
            ContactKind.Email => Email(contact.Value),
            ContactKind.Website => Website(contact.Value),
            _ => null,
        };
    }

    private static string? Website(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var address = value.Trim();
        if (address.Contains(' ', StringComparison.Ordinal))
        {
            return null;
        }

        return address.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? address
            : "https://" + address;
    }
}
