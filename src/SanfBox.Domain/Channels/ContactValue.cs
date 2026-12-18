namespace SanfBox.Domain.Channels;

/// <summary>
/// What a contact value has to look like before it is stored, per kind, in one place. A phone number with letters in it, or an email
/// without an at-sign, is not a contact: it is a line somebody typed and the operator would find out about it when they tried to use it.
/// One rule, because the route that records a contact and the screen that shows it must not disagree about what a contact is.
/// </summary>
public static class ContactValue
{
    /// <summary>
    /// The value as it should be stored, or a sentence saying why it cannot be. Trimming and the shape of each kind are decided here; the
    /// caller decides who recorded it and when.
    /// </summary>
    public static bool TryNormalise(ContactKind kind, string? raw, out string value, out string? reason)
    {
        value = string.Empty;
        reason = null;

        var trimmed = (raw ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            reason = "اكتب جهة الاتصال الأول.";
            return false;
        }

        if (trimmed.Length > 200)
        {
            reason = "جهة الاتصال طويلة أكتر من اللازم.";
            return false;
        }

        switch (kind)
        {
            case ContactKind.Phone:
            case ContactKind.WhatsApp:
                return TryPhone(trimmed, out value, out reason);

            case ContactKind.Email:
                return TryEmail(trimmed, out value, out reason);

            case ContactKind.Username:
                return TryUsername(trimmed, out value, out reason);

            case ContactKind.Website:
                return TryWebsite(trimmed, out value, out reason);

            default:
                value = trimmed;
                return true;
        }
    }

    private static bool TryPhone(string trimmed, out string value, out string? reason)
    {
        value = string.Empty;
        reason = null;

        // Spaces, dashes and brackets are how people write numbers, not what a number is.
        var digits = new string([.. trimmed.Where(character => character is not (' ' or '-' or '(' or ')' or '.'))]);
        var plus = digits.StartsWith('+');
        var body = plus ? digits[1..] : digits;

        if (body.Length is < 8 or > 15 || !body.All(char.IsAsciiDigit))
        {
            reason = "رقم التليفون لازم يكون أرقام بس، من ٨ لـ ١٥ رقم، ويقدر يبدأ بـ +.";
            return false;
        }

        value = plus ? "+" + body : body;
        return true;
    }

    private static bool TryEmail(string trimmed, out string value, out string? reason)
    {
        value = string.Empty;
        reason = null;

        var at = trimmed.IndexOf('@', StringComparison.Ordinal);
        var lastAt = trimmed.LastIndexOf('@');
        if (at <= 0 || at != lastAt || trimmed.Contains(' ', StringComparison.Ordinal))
        {
            reason = "الإيميل لازم يكون فيه @ واحد، وفيه حاجة قبله، ومن غير مسافات.";
            return false;
        }

        var domain = trimmed[(at + 1)..];
        if (domain.Length < 3 || !domain.Contains('.', StringComparison.Ordinal) || domain.StartsWith('.') || domain.EndsWith('.'))
        {
            reason = "الإيميل لازم يكون فيه دومين بعد الـ @، زي example.com.";
            return false;
        }

        value = trimmed.ToLowerInvariant();
        return true;
    }

    private static bool TryUsername(string trimmed, out string value, out string? reason)
    {
        value = string.Empty;
        reason = null;

        var handle = trimmed.StartsWith('@') ? trimmed[1..] : trimmed;
        if (handle.Length is < 3 or > 64 || !handle.All(character => char.IsAsciiLetterOrDigit(character) || character == '_'))
        {
            reason = "اسم الحساب لازم يكون حروف أو أرقام أو _ ، من غير مسافات، ويقدر يبدأ بـ @.";
            return false;
        }

        value = "@" + handle;
        return true;
    }

    private static bool TryWebsite(string trimmed, out string value, out string? reason)
    {
        value = string.Empty;
        reason = null;

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var address)
            || (address.Scheme != Uri.UriSchemeHttp && address.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(address.Host))
        {
            reason = "الموقع لازم يكون لينك كامل يبدأ بـ http أو https.";
            return false;
        }

        value = trimmed;
        return true;
    }
}
