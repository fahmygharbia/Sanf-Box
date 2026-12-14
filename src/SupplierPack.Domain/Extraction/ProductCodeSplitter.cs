using System.Text.RegularExpressions;

namespace SupplierPack.Domain.Extraction;

/// <summary>
/// A supplier often writes the product code at the end of the name ("استرولر كيديلو كود 6530"). The pack
/// has a code column, so the code is moved there instead of sitting inside the name.
/// </summary>
public static partial class ProductCodeSplitter
{
    [GeneratedRegex(@"\s+(?:كود\s*)?(?<code>(?=[A-Za-z0-9\-]*\d)[A-Za-z0-9\-]{2,8})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingCode();

    public static (string? Name, string? Sku) Split(string? name, string? sku)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return (name, sku);
        }

        var trimmed = name.Trim()
            .TrimEnd('\u200E', '\u200F', '\uFEFF', '\u00A0')
            .Trim();

        var match = TrailingCode().Match(trimmed);
        if (!match.Success)
        {
            return (name, sku);
        }

        var withoutCode = trimmed[..match.Index].Trim();
        if (withoutCode.Length < 3 || withoutCode.Count(char.IsLetter) < 3)
        {
            return (trimmed, sku);
        }

        return (withoutCode, sku ?? match.Groups["code"].Value.ToUpperInvariant());
    }
}
