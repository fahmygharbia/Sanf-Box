using System.Text.RegularExpressions;

namespace SanfBox.Domain.Extraction;

/// <summary>What a post is, before anything tries to make a catalogue row out of it.</summary>
public enum PostKind
{
    /// <summary>The post describes a product, so it may become a row.</summary>
    Product,

    /// <summary>A greeting or a channel announcement: it names no product.</summary>
    Greeting,

    /// <summary>A bare offer ("عرض اليوم", "خصم ٢٠٪"): a price with nothing to sell.</summary>
    Offer,
}

/// <summary>
/// Judges a whole post before it becomes a row. A supplier channel writes greetings and offers between
/// its products ("أهلاً بيكم", "عرض اليوم خصم ٢٠٪"), and none of those is a product with a place in the
/// pack: they have no name, no code and nothing to show. The rule is deliberately narrow, so a real
/// product whose caption opens with a greeting still counts as a product: every word of every line has
/// to belong to the greeting and offer vocabulary, otherwise the post is left alone.
/// </summary>
public static partial class PostKindClassifier
{
    private static readonly string[] GreetingWords =
    [
        "اهلا", "سهلا", "مرحبا", "مرحبتين", "السلام", "عليكم", "رحمه", "الله", "بركاته",
        "بيكم", "بكم", "يسعدنا", "يسعد", "نورتوا", "نورتم", "منورين", "منور", "صباح",
        "مساء", "الخير", "النور", "تحياتنا", "تحيه", "عوده", "رجعنا", "عدنا", "اهلين",
        "hello", "hi", "welcome",
    ];

    private static readonly string[] OfferWords =
    [
        "عرض", "العرض", "عروض", "عرضنا", "عروضنا", "خصم", "الخصم", "خصومات", "تخفيض", "تخفيضات",
        "اوفر", "اوفير", "سيل", "offer", "offers", "sale", "discount", "promo",
    ];

    /// <summary>Words that carry no product: they glue a greeting or an offer together.</summary>
    private static readonly string[] FillerWords =
    [
        "من", "في", "على", "علي", "الي", "مع", "او", "يا", "كل", "جميع", "جميعا", "لكم", "لك",
        "عندنا", "لدينا", "النهارده", "اليوم", "الان", "دلوقتي", "دلوقت", "بمناسبه", "مناسبه",
        "افتتاح", "الافتتاح", "جديد", "جديدنا", "الجديد", "حصري", "حصريا", "لفتره", "فتره",
        "محدوده", "محدود", "كام", "ده", "دي", "قناتنا", "جروبنا", "صفحتنا", "عملائنا", "الكرام",
        "متابعينا", "الاعزاء", "عزيزي", "عزيزنا", "العميل", "لعملائنا", "المزيد", "تفاصيل",
        "التفاصيل", "استمتعوا", "استمتع", "اغتنم", "اغتنموا", "فرصه", "قريبا", "قادم", "قادمه",
        "بس", "فقط", "لكل", "لجميع", "خلال", "هذا", "هذه", "خاص", "خاصه",
    ];

    [GeneratedRegex(@"^\s*(?:#\S+\s*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex HashtagOnly();

    [GeneratedRegex(@"[\d.,:%/\\\-–—+]+", RegexOptions.CultureInvariant)]
    private static partial Regex NumbersAndMarks();

    /// <summary>
    /// Judges a post's text. Two questions, in order: does it talk like a greeting or an offer, and does
    /// every word in it belong to that talk? A greeting or an offer whose words are all greeting, offer
    /// and filler words names no product, so it gets no row. One word outside that vocabulary makes it a
    /// product again, so a real product whose caption opens with "أهلاً" is never thrown away.
    /// </summary>
    public static PostKind Classify(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return PostKind.Product;
        }

        var normalised = ArabicText.Normalize(text);
        var words = Words(normalised);
        if (words.Count == 0)
        {
            return PostKind.Product;
        }

        var greeting = words.Any(word => IsIn(word, GreetingWords));
        var offer = words.Any(word => IsIn(word, OfferWords));

        if (!greeting && !offer)
        {
            return PostKind.Product;
        }

        foreach (var word in words)
        {
            if (IsIn(word, GreetingWords) || IsIn(word, OfferWords) || IsIn(word, FillerWords))
            {
                continue;
            }

            return PostKind.Product;
        }

        return greeting ? PostKind.Greeting : PostKind.Offer;
    }

    private static List<string> Words(string text) =>
        [.. NumbersAndMarks()
            .Replace(text, " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => new string([.. word.Where(char.IsLetter)]))
            .Where(word => word.Length > 0)];

    /// <summary>"وسهلا" is "و" + "سهلا": the conjunction is not part of the word it joins.</summary>
    private static bool IsIn(string word, string[] vocabulary) =>
        vocabulary.Contains(word, StringComparer.OrdinalIgnoreCase)
        || (word.Length > 2 && word[0] == 'و' && vocabulary.Contains(word[1..], StringComparer.OrdinalIgnoreCase));
}
