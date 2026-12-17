namespace SanfBox.Domain.Importing;

/// <summary>
/// The word a person reads for the field a fault names.
///
/// The faults carry a key - <c>cartonPrice</c>, <c>image</c> - because that is what the code and the payload use, and a key is
/// not something to put inside an Arabic sentence on a merchant's screen. The label lives here, beside the validator that emits
/// the keys, rather than in a screen: the server owns the vocabulary, so a key added to a refusal cannot reach a person without
/// a word, and there is one map to keep rather than one per client.
///
/// <see cref="Unknown"/> is what a key this map does not know gets, which is deliberately not the key itself: the reason beside
/// it already says what is wrong, and a payload's vocabulary is not the merchant's business.
/// </summary>
public static class ImportFieldLabels
{
    public const string Unknown = "حقل";

    /// <summary>The label for a fault's field key. Case-insensitive, because the payload uses camelCase.</summary>
    public static string For(string? field) => (field ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "title" => "الاسم",
        "sku" => "الكود",
        "category" => "التصنيف",
        "unitprice" => "سعر الوحدة",
        "cartonprice" => "سعر الكرتونة",
        "currency" => "العملة",
        "unit" => "الوحدة",
        "unitspercarton" => "الكرتونة كام",
        "minimumorder" => "أقل طلب",
        "image" or "imagereference" => "الصورة",
        _ => Unknown,
    };
}
