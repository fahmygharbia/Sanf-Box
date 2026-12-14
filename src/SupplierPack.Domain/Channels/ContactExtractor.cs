using System.Text.RegularExpressions;

namespace SupplierPack.Domain.Channels;

/// <summary>
/// Reads the contacts a channel bio publishes. Nothing is invented: a number only appears here if the
/// bio printed it, and a phone is normalised to one shape so the pack does not show the same line twice.
/// </summary>
public static partial class ContactExtractor
{
    [GeneratedRegex(@"(?:\+?20)?0?1[0125]\d{8}", RegexOptions.CultureInvariant)]
    private static partial Regex Mobile();

    [GeneratedRegex(@"(?:\+?20)?0[2-9]\d{7,8}", RegexOptions.CultureInvariant)]
    private static partial Regex Landline();

    [GeneratedRegex(@"[\w\.\-]+@[\w\.\-]+\.\w{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    [GeneratedRegex(@"wa\.me/(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WhatsAppLink();

    [GeneratedRegex(@"(?:https?://)?(?:www\.)?([a-z0-9\-]+\.(?:com|net|org|eg|sa|ae|store|shop|site|co))(?:/\S*)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Website();

    [GeneratedRegex(@"(?<![\w@])@([A-Za-z0-9_]{4,32})", RegexOptions.CultureInvariant)]
    private static partial Regex Username();

    public static IReadOnlyList<SupplierContact> FromAbout(string? about)
    {
        if (string.IsNullOrWhiteSpace(about))
        {
            return [];
        }

        var contacts = new List<SupplierContact>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        void Add(ContactKind kind, string value)
        {
            if (seen.Add(kind + ":" + value))
            {
                contacts.Add(new SupplierContact(kind, value));
            }
        }

        foreach (Match match in WhatsAppLink().Matches(about))
        {
            var digits = match.Groups[1].Value;
            Add(ContactKind.WhatsApp, digits.StartsWith("20", StringComparison.Ordinal) ? "+" + digits : "+20" + digits);
        }

        // A number is on WhatsApp only when the bio says so next to it, or links wa.me. The bio often
        // puts the words on one line and the number on the next, so the check looks at both.
        var aboutLines = about.Split('\n');
        for (var index = 0; index < aboutLines.Length; index++)
        {
            var line = aboutLines[index];
            var previous = index > 0 ? aboutLines[index - 1] : string.Empty;
            var mentionsWhatsApp = line.Contains("واتس", StringComparison.Ordinal)
                || line.Contains("whatsapp", StringComparison.OrdinalIgnoreCase)
                || previous.Contains("واتس", StringComparison.Ordinal)
                || previous.Contains("whatsapp", StringComparison.OrdinalIgnoreCase);

            foreach (Match match in Mobile().Matches(line))
            {
                var phone = NormalisePhone(match.Value);
                Add(ContactKind.Phone, phone);
                if (mentionsWhatsApp)
                {
                    Add(ContactKind.WhatsApp, phone);
                }
            }
        }

        foreach (Match match in Mobile().Matches(about))
        {
            Add(ContactKind.Phone, NormalisePhone(match.Value));
        }

        foreach (Match match in Landline().Matches(about))
        {
            Add(ContactKind.Phone, NormalisePhone(match.Value));
        }

        foreach (Match match in Email().Matches(about))
        {
            Add(ContactKind.Email, match.Value.ToLowerInvariant());
        }

        foreach (Match match in Username().Matches(about))
        {
            Add(ContactKind.Username, "@" + match.Groups[1].Value);
        }

        foreach (Match match in Website().Matches(about))
        {
            Add(ContactKind.Website, match.Groups[1].Value.ToLowerInvariant());
        }

        return contacts;
    }

    private static string NormalisePhone(string raw)
    {
        var digits = new string([.. raw.Where(char.IsAsciiDigit)]);
        if (digits.StartsWith("0020", StringComparison.Ordinal))
        {
            digits = digits[4..];
        }
        else if (digits.StartsWith("20", StringComparison.Ordinal) && digits.Length == 12)
        {
            digits = digits[2..];
        }

        if (digits.StartsWith('0'))
        {
            digits = digits[1..];
        }

        return "+20" + digits;
    }
}
