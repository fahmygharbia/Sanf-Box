namespace SanfBox.Infrastructure.Images;

/// <summary>
/// The rule that decides what a printed corner number means, and it is deliberately blunt: a number
/// printed on a picture is never a price. Measured on 44 real posts, the printed number never once
/// equalled the price in the post's own text. It is a carton count only when the words beside it say
/// pieces, or when the post's text states the same number as its carton count. Everything else is
/// left for a person.
/// </summary>
public static class StampMeaning
{
    private static readonly string[] CountWords =
    [
        "قطعة", "قطعه", "حبة", "حبه", "عدد", "pcs", "pc", "piece", "pieces", "كرتونة", "كرتونه",
        "كارتونة", "كارتونه", "دستة", "دسته",
    ];

    private static readonly string[] PriceWords =
    [
        "جنيه", "جنية", "جنيهات", "egp", "le", "ريال", "درهم", "دولار", "ج.م", "جم", "ج",
    ];

    public static (bool IsUnitsPerCarton, bool SawPriceWord) Read(CornerStamp stamp, int? textUnitsPerCarton)
    {
        ArgumentNullException.ThrowIfNull(stamp);

        if (textUnitsPerCarton is { } textValue && textValue == stamp.Value)
        {
            return (true, false);
        }

        var joined = string.Join(' ', stamp.NeighbourWords).ToLowerInvariant();
        var sawPrice = PriceWords.Any(word => joined.Contains(word, StringComparison.Ordinal));
        var sawCount = CountWords.Any(word => joined.Contains(word, StringComparison.Ordinal));

        return (sawCount && !sawPrice, sawPrice);
    }
}
