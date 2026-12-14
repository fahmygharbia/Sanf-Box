namespace SupplierPack.Domain.Extraction;

/// <summary>Currency as the channels write it, mapped to the code the pack prints.</summary>
public static class CurrencyWords
{
    public const string EgyptianPound = "EGP";

    private static readonly (string Word, string Code)[] Words =
    [
        ("ج.م", EgyptianPound),
        ("جم", EgyptianPound),
        ("جنيه", EgyptianPound),
        ("جنية", EgyptianPound),
        ("جنيهات", EgyptianPound),
        ("egp", EgyptianPound),
        ("le", EgyptianPound),
        ("ج", EgyptianPound),
        ("ريال", "SAR"),
        ("sar", "SAR"),
        ("ر.س", "SAR"),
        ("درهم", "AED"),
        ("aed", "AED"),
        ("دولار", "USD"),
        ("usd", "USD"),
        ("$", "USD"),
    ];

    public static string? FromWord(string? word)
    {
        if (string.IsNullOrWhiteSpace(word))
        {
            return null;
        }

        var normalised = ArabicText.Normalize(word).Trim().ToLowerInvariant();
        foreach (var (candidate, code) in Words)
        {
            if (string.Equals(normalised, candidate, StringComparison.Ordinal))
            {
                return code;
            }
        }

        return null;
    }
}
