using System.Text.RegularExpressions;

namespace SanfBox.Domain.Extraction;

/// <summary>Why a line of post text was refused as a product name.</summary>
public enum ProductNameVerdict
{
    /// <summary>The line names something and may be printed.</summary>
    Accepted,

    /// <summary>The line talks about money only ("سعر القطعه 155"), so it names nothing.</summary>
    PriceLine,

    /// <summary>The line is a stock notice or a shout ("تم النفاذ", "عرض جديد"), not a product.</summary>
    Announcement,

    /// <summary>The line is scraps: digits, symbols or the same letter over and over.</summary>
    BrokenCharacters,
}

/// <summary>
/// Judges one line of a post before it is allowed to become a product name. A price line, a sold-out
/// notice and a run of broken characters are all things a channel writes constantly, and printing any
/// of them in the name column is worse than printing a dash and asking a person to look.
/// </summary>
public static partial class ProductNameGuard
{
    private static readonly string[] PriceWords =
    [
        "سعر", "السعر", "بسعر", "سعره", "جمله", "الجمله", "بالجمله", "للجمله",
        "قطعه", "القطعه", "للقطعه", "قطعة", "القطعة",
        "حبه", "الحبه", "للحبه", "وحده", "الوحده", "للوحده", "واحده", "الواحده",
        "كرتونه", "الكرتونه", "للكرتونه", "كرتون", "الكرتون", "كارتونه", "الكارتونه", "للكارتونه",
        "كارتون", "الكارتون", "دسته", "الدسته", "دست", "الدست", "علبه", "العلبه",
        "جنيه", "جنية", "جنيهات", "بالجنيه", "ريال", "درهم", "دولار", "قرش", "قروش",
        "ج", "جم", "egp", "le", "sar", "aed", "usd", "فقط", "قطع",
    ];

    private static readonly string[] AnnouncementWords =
    [
        "تم", "النفاذ", "نفاذ", "نفذ", "نفد", "خلص", "خلصت", "انتهي", "انتهت",
        "البيع", "بيع", "مباع", "مباعه",
        "غير", "مش", "لا", "يوجد", "موجود", "متوفر", "متوفره", "متاح", "متاحه",
        "الحجز", "حجز", "محجوز", "مطلوب", "قريبا", "جديد", "جديده", "وصل", "وصلنا",
        "حديثا", "الكميه", "الكمية", "محدوده", "محدود", "اخر", "آخر", "قطعه", "قطعة",
        "للبيع", "متوفرين", "تمن", "سولد", "sold", "out", "unavailable", "available",
        "new", "soon", "restock", "الجديد", "جديدنا", "شوفوا", "الحقوا", "بسرعه",
        "هاااام", "هام", "تنبيه", "اعلان", "اعلان", "جدا", "عاجل",
        "عرض", "العرض", "خصم", "الخصم", "تخفيض", "التخفيض", "اوفر", "اوفير",
        "من", "المخزن", "مخزن", "الستوك", "ستوك", "stock",
        "للتواصل", "التواصل", "واتساب", "واتس", "رقم", "للطلب", "الطلب", "شحن", "الشحن",
    ];

    [GeneratedRegex(@"[\d.,:%/\\\-–—]+", RegexOptions.CultureInvariant)]
    private static partial Regex NumbersAndMarks();

    /// <summary>Judges a line that has already been stripped of links, handles and phone numbers.</summary>
    public static ProductNameVerdict Judge(string? line)
    {
        var text = ArabicText.CollapseSpaces(ArabicText.Normalize(line));
        if (text.Length == 0)
        {
            return ProductNameVerdict.BrokenCharacters;
        }

        var letters = text.Count(char.IsLetter);
        var digits = text.Count(char.IsDigit);

        if (letters == 0)
        {
            return digits > 0 ? ProductNameVerdict.PriceLine : ProductNameVerdict.BrokenCharacters;
        }

        var words = NumbersAndMarks()
            .Replace(text, " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new string([.. word.Where(char.IsLetterOrDigit)]))
            .Where(word => word.Length > 0)
            .ToList();

        if (words.Count == 0)
        {
            return ProductNameVerdict.BrokenCharacters;
        }

        if (words.All(word => IsOneOf(word, PriceWords)))
        {
            return ProductNameVerdict.PriceLine;
        }

        if (words.All(word => IsOneOf(word, AnnouncementWords)))
        {
            return ProductNameVerdict.Announcement;
        }

        if (LooksBroken(text, letters, digits))
        {
            return ProductNameVerdict.BrokenCharacters;
        }

        return ProductNameVerdict.Accepted;
    }

    private static bool IsOneOf(string word, string[] vocabulary) =>
        vocabulary.Contains(word, StringComparer.OrdinalIgnoreCase);

    /// <summary>Shape tests for text that survived the vocabulary rules but still is not words.</summary>
    private static bool LooksBroken(string text, int letters, int digits)
    {
        if (letters < 3)
        {
            return true;
        }

        if (digits > letters)
        {
            return true;
        }

        var marks = text.Count(character => !char.IsLetterOrDigit(character) && !char.IsWhiteSpace(character));
        if (marks > 0 && marks * 2 > letters)
        {
            return true;
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return true;
        }

        if (!words.Any(word => word.Count(char.IsLetter) >= 3))
        {
            return true;
        }

        // "ااااااا" and "٣٣٣٣٣٣٣٣": one letter, or two, repeated over and over.
        var distinctLetters = text.Where(char.IsLetter).Distinct().Count();
        if (letters >= 6 && distinctLetters <= 2)
        {
            return true;
        }

        var scraps = words.Count(word => word.Length <= 2);
        return words.Length >= 3 && scraps * 2 > words.Length;
    }
}
