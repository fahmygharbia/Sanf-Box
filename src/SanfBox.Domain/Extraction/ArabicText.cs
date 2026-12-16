using System.Globalization;
using System.Text;

namespace SanfBox.Domain.Extraction;

/// <summary>
/// Normalisation for matching only. What is stored and printed stays the channel's own text; this
/// turns it into a form the patterns can see, because the same post mixes Arabic-Indic digits,
/// Persian digits, tatweel and the four shapes of alef.
/// </summary>
public static class ArabicText
{
    private static readonly char[] Tatweel = ['\u0640'];

    public static string Normalize(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            builder.Append(character switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (character - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (character - '\u06F0')),
                '\u0623' or '\u0625' or '\u0622' or '\u0671' => '\u0627',
                '\u0649' => '\u064A',
                '\u0629' => '\u0647',
                '\u06CC' => '\u064A',
                '\u06A9' => '\u0643',
                '\u00A0' => ' ',
                '\u060C' => ',',
                '\u061B' => ';',
                '\u061F' => '?',
                _ => character,
            });
        }

        return builder.ToString().Replace("\u0640", string.Empty, StringComparison.Ordinal);
    }

    /// <summary>
    /// Arabic-Indic and Persian digits written as ASCII, and nothing else touched. A product code is compared as a
    /// code, so it must not be run through the letter folding above: "SKU-٤٠" and "SKU-40" are one code, but the
    /// letters around it are the supplier's and stay as written.
    /// </summary>
    public static string DigitsToAscii(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            builder.Append(character switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (character - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (character - '\u06F0')),
                _ => character,
            });
        }

        return builder.ToString();
    }

    /// <summary>True when the text carries at least one letter, so a row of digits is not a name.</summary>
    public static bool HasLetters(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        foreach (var character in text)
        {
            if (char.IsLetter(character))
            {
                return true;
            }
        }

        return false;
    }

    public static string CollapseSpaces(string text)
    {
        var builder = new StringBuilder(text.Length);
        var previousWasSpace = false;
        foreach (var character in text)
        {
            if (char.IsWhiteSpace(character))
            {
                if (!previousWasSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                previousWasSpace = true;
                continue;
            }

            previousWasSpace = false;
            builder.Append(character);
        }

        return builder.ToString().Trim();
    }

    public static decimal? ParseAmount(string? digits)
    {
        if (string.IsNullOrWhiteSpace(digits))
        {
            return null;
        }

        var cleaned = digits.Replace(",", string.Empty, StringComparison.Ordinal).Trim();
        if (decimal.TryParse(cleaned, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount))
        {
            return amount;
        }

        return null;
    }
}
