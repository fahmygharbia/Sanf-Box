using System.Text.RegularExpressions;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Domain.Extraction;

/// <summary>
/// Reads a post's text into the fields a catalogue row can carry. Two rules shape it:
/// a price only ever comes from this text (never from a picture), and a number is only a carton
/// count when the words around it say so.
/// </summary>
public static partial class PostTextParser
{
    private const string Currency = @"(?:ج\.?م|جم|جنيه|جنية|جنيهات|egp|le|ريال|sar|ر\.?س|درهم|aed|دولار|usd|ج|\$)";
    private const string Number = @"(\d{1,3}(?:,\d{3})+|\d{1,6}(?:\.\d+)?)";

    [GeneratedRegex(Currency + @"|" + Number, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PriceToken();

    [GeneratedRegex(@"(?<num>" + Number + @")\s*(?<cur>" + Currency + @")", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NumberThenCurrency();

    [GeneratedRegex(@"سعر\s*(?<what>القطعه|القطعة|الحبه|الحبة|الوحده|الوحدة|الواحدة|الجمله|الجملة|الكرتونه|الكرتونة|الكارتونه|الكارتونة|الكرتون|العلبه|العلبة|الدستة|الدستة)?\s*[:=\-]?\s*(?<num>" + Number + @")\s*(?<cur>" + Currency + @")?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PriceKeyword();

    [GeneratedRegex(@"(?<num>\d{1,4})\s*(?:قطعه|قطعة|حبه|حبة|وحده|وحدة|pcs|pc|pieces?|piece)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PiecesCount();

    [GeneratedRegex(@"(?:كرتونه|كرتونة|كارتونه|كارتونة|الكرتونه|الكرتونة|الكرتون|كرتون|carton)\s*(?:من|فيه|فيها|بها|بيه)?\s*[:=\-]?\s*(?<num>\d{1,4})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CartonThenCount();

    [GeneratedRegex(@"(?<num>\d{1,4})\s*(?:في|فى|/|×|x)\s*(?:ال)?(?:كرتونه|كرتونة|كارتونه|كارتونة|كرتون)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountThenCarton();

    [GeneratedRegex(@"(?:كود|كود المنتج|sku|item|model|موديل)\s*(?:no\.?)?\s*[:#\-]?\s*(?<sku>[A-Za-z]{1,4}[-]?\d{2,6}[A-Za-z0-9-]*)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SkuKeyword();

    [GeneratedRegex(@"(?<sku>[A-Z]{2,4}-\d{3,6})", RegexOptions.CultureInvariant)]
    private static partial Regex SkuCode();

    [GeneratedRegex(@"\s+(?:كود\s*)?(?<code>\d{3,6})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingCode();

    [GeneratedRegex(@"الكميه|الكمية|quantity|qty", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuantityWord();

    [GeneratedRegex(@"(?:\+?\d[\d\s\-()]{7,}\d)|(?:wa\.me/\d+)|(?:https?://\S+)|(?:www\.\S+)|(?:@[A-Za-z0-9_]{3,})|(?:t\.me/\S+)", RegexOptions.CultureInvariant)]
    private static partial Regex ContactNoise();

    [GeneratedRegex(@"^\s*(?:#\S+\s*)+$", RegexOptions.CultureInvariant)]
    private static partial Regex HashtagOnly();

    private static readonly string[] CartonWords =
        ["كرتون", "كرتونه", "كارتون", "carton", "الكرتون", "دستة", "دسته", "دست"];

    private static readonly string[] UnitWords =
        ["القطعه", "القطعة", "الحبه", "الحبة", "الوحده", "الوحدة", "الواحدة", "للوحدة", "للوحده", "piece"];

    public static ParsedPost Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return ParsedPost.Empty;
        }

        var normalised = ArabicText.Normalize(text);
        var lines = normalised
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var prices = new List<PriceReading>();
        foreach (var line in lines)
        {
            CollectPrices(line, prices);
        }

        var (name, rejection, sample) = FindName(lines);
        var sku = FindSku(normalised);
        (name, sku) = ProductCodeSplitter.Split(name, sku);

        return new ParsedPost
        {
            Name = name,
            NameRejection = name is null ? rejection : null,
            RejectedNameSample = name is null ? sample : null,
            Sku = sku,
            UnitsPerCarton = FindUnitsPerCarton(lines),
            Quantity = FindQuantity(lines),
            Prices = Deduplicate(prices),
        };
    }

    private static void CollectPrices(string line, List<PriceReading> prices)
    {
        var kind = ClassifyLine(line);

        foreach (Match match in PriceKeyword().Matches(line))
        {
            var amount = ArabicText.ParseAmount(match.Groups["num"].Value);
            if (amount is null or <= 0)
            {
                continue;
            }

            var what = match.Groups["what"].Value;
            var priceKind = what.Length == 0 ? kind : ClassifyWord(what) ?? kind;
            var currency = CurrencyWords.FromWord(match.Groups["cur"].Value) ?? CurrencyWords.EgyptianPound;
            prices.Add(new PriceReading(new Money(amount.Value, currency), priceKind, Evidence(line)));
        }

        foreach (Match match in NumberThenCurrency().Matches(line))
        {
            var amount = ArabicText.ParseAmount(match.Groups["num"].Value);
            if (amount is null or <= 0)
            {
                continue;
            }

            var currency = CurrencyWords.FromWord(match.Groups["cur"].Value) ?? CurrencyWords.EgyptianPound;
            prices.Add(new PriceReading(new Money(amount.Value, currency), kind, Evidence(line)));
        }
    }

    private static IReadOnlyList<PriceReading> Deduplicate(List<PriceReading> prices)
    {
        var kept = new List<PriceReading>();
        foreach (var price in prices)
        {
            var duplicate = kept.Any(existing =>
                existing.Kind == price.Kind && existing.Amount == price.Amount);
            if (!duplicate)
            {
                kept.Add(price);
            }
        }

        return kept;
    }

    private static PriceKind ClassifyLine(string line)
    {
        foreach (var word in CartonWords)
        {
            if (line.Contains(word, StringComparison.OrdinalIgnoreCase))
            {
                return PriceKind.Carton;
            }
        }

        return PriceKind.Unit;
    }

    private static PriceKind? ClassifyWord(string word)
    {
        foreach (var candidate in CartonWords)
        {
            if (word.Contains(candidate, StringComparison.OrdinalIgnoreCase))
            {
                return PriceKind.Carton;
            }
        }

        foreach (var candidate in UnitWords)
        {
            if (word.Contains(candidate, StringComparison.OrdinalIgnoreCase))
            {
                return PriceKind.Unit;
            }
        }

        return null;
    }

    /// <summary>
    /// The first line that reads like a product name. A price line, a stock notice or a run of broken
    /// characters is never a name: it is remembered as the reason the row has no name, so the row can go
    /// to a person instead of printing the price where the product should be.
    /// </summary>
    private static (string? Name, ProductNameVerdict? Rejection, string? Sample) FindName(IReadOnlyList<string> lines)
    {
        ProductNameVerdict? rejection = null;
        string? sample = null;

        void Refuse(ProductNameVerdict verdict, string line)
        {
            rejection ??= verdict;
            sample ??= TrimName(line);
        }

        foreach (var line in lines)
        {
            if (HashtagOnly().IsMatch(line))
            {
                continue;
            }

            var candidate = StripNoise(line);
            if (candidate.Length < 3 || candidate.Length > 140)
            {
                continue;
            }

            var verdict = ProductNameGuard.Judge(candidate);
            if (verdict != ProductNameVerdict.Accepted)
            {
                Refuse(verdict, candidate);
                continue;
            }

            if (!ArabicText.HasLetters(candidate))
            {
                continue;
            }

            // A line that is only a price ("سعر الجمله 440 ج") names nothing.
            var withoutPrices = NumberThenCurrency().Replace(candidate, string.Empty);
            withoutPrices = PriceKeyword().Replace(withoutPrices, string.Empty);
            var words = StripNoise(withoutPrices);
            words = StripNoise(SkuKeyword().Replace(words, " "));
            if (words.Length < 3 || !ArabicText.HasLetters(words) || words.Count(char.IsLetter) < 3)
            {
                Refuse(ProductNameVerdict.PriceLine, candidate);
                continue;
            }

            if (LooksLikeContactLine(words))
            {
                Refuse(ProductNameVerdict.Announcement, candidate);
                continue;
            }

            if (IsOnlyPriceWords(words))
            {
                Refuse(ProductNameVerdict.PriceLine, candidate);
                continue;
            }

            return (TrimName(words), null, null);
        }

        return (null, rejection, sample);
    }

    private static readonly string[] NotNames =
    [
        "سعر", "السعر", "الجمله", "الجملة", "جمله", "جملة", "الكرتونه", "الكرتونة", "القطعه", "القطعة",
        "للكرتونه", "للكرتونة", "للتواصل", "واتساب", "الشحن", "متوفر", "جديد", "عرض", "خصم", "تخفيض",
    ];

    /// <summary>A line that only talks about the price names nothing, so it must not become a name.</summary>
    private static bool IsOnlyPriceWords(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || words.Length > 3)
        {
            return false;
        }

        foreach (var word in words)
        {
            var cleaned = new string([.. word.Where(char.IsLetter)]);
            if (cleaned.Length == 0)
            {
                continue;
            }

            if (!NotNames.Contains(cleaned, StringComparer.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    private static bool LooksLikeContactLine(string line) =>
        line.Contains("واتس", StringComparison.Ordinal)
        || line.Contains("للتواصل", StringComparison.Ordinal)
        || line.Contains("للطلب", StringComparison.Ordinal)
        || line.Contains("شحن", StringComparison.Ordinal)
        || line.StartsWith("رقم", StringComparison.Ordinal);

    private static string StripNoise(string line)
    {
        var cleaned = ContactNoise().Replace(line, " ");
        cleaned = cleaned.Replace("\u200F", string.Empty, StringComparison.Ordinal)
            .Replace("\u200E", string.Empty, StringComparison.Ordinal)
            .Replace("\uFE0F", string.Empty, StringComparison.Ordinal)
            .Replace("\u20E3", string.Empty, StringComparison.Ordinal);

        var builder = new System.Text.StringBuilder(cleaned.Length);
        foreach (var character in cleaned)
        {
            if (char.IsLetterOrDigit(character)
                || char.IsWhiteSpace(character)
                || character is '-' or '_' or '&' or '+' or '%' or '/'
                || (character >= 0x0600 && character <= 0x06FF)
                || (character >= 0x0750 && character <= 0x077F))
            {
                builder.Append(character);
            }
            else if (character is ':' or '=' or ',' or '.' or ';' or '!' or '?' or '\'' or '"')
            {
                builder.Append(' ');
            }
        }

        var collapsed = ArabicText.CollapseSpaces(builder.ToString());
        return collapsed.Trim(' ', '-', '_', '&', '+', '%', '/', ':');
    }

    private static string TrimName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length > 140)
        {
            trimmed = trimmed[..140].TrimEnd();
        }

        return trimmed;
    }

    private static string? FindSku(string normalised)
    {
        var keyword = SkuKeyword().Match(normalised);
        if (keyword.Success)
        {
            return keyword.Groups["sku"].Value.ToUpperInvariant();
        }

        var code = SkuCode().Match(normalised);
        return code.Success ? code.Groups["sku"].Value.ToUpperInvariant() : null;
    }

    private static int? FindUnitsPerCarton(IReadOnlyList<string> lines)
    {
        foreach (var line in lines)
        {
            var hasCarton = CartonWords.Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase));

            foreach (Match match in CartonThenCount().Matches(line))
            {
                if (TryCount(match.Groups["num"].Value, out var value))
                {
                    return value;
                }
            }

            foreach (Match match in CountThenCarton().Matches(line))
            {
                if (TryCount(match.Groups["num"].Value, out var value))
                {
                    return value;
                }
            }

            if (!hasCarton)
            {
                continue;
            }

            foreach (Match match in PiecesCount().Matches(line))
            {
                if (TryCount(match.Groups["num"].Value, out var value))
                {
                    return value;
                }
            }
        }

        return null;
    }

    private static int? FindQuantity(IReadOnlyList<string> lines)
    {
        foreach (var line in lines)
        {
            if (!QuantityWord().IsMatch(line))
            {
                continue;
            }

            var match = Regex.Match(line, @"(\d{1,5})", RegexOptions.CultureInvariant);
            if (match.Success && TryCount(match.Groups[1].Value, out var value))
            {
                return value;
            }
        }

        return null;
    }

    private static bool TryCount(string digits, out int value)
    {
        value = 0;
        if (!int.TryParse(digits, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        if (parsed is < 2 or > 1000)
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static string Evidence(string line) => ArabicText.CollapseSpaces(line);
}
