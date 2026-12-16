using System.Globalization;
using System.Text;

namespace SanfBox.Api;

/// <summary>
/// The name the file arrives with. Someone who receives it on a phone should know what it is from the name
/// alone: the source it was built from, and the day, and nothing that reads like machinery. Arabic is kept
/// as it is, because that is what the people receiving these files read.
/// </summary>
internal static class PackFileName
{
    /// <summary>Long enough for a real shop name, short enough that the date is still visible on a phone.</summary>
    private const int MaxStemLength = 80;

    private const string Fallback = "ملف المنتجات";

    private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    public static string For(string? source, DateTimeOffset when, string extension)
    {
        var stem = Clean(source);
        var date = when.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var name = stem.Length == 0 ? Fallback + " " + date : stem + " " + date;
        return name + "." + extension;
    }

    /// <summary>One line, no path separators, no characters a file system refuses, no trailing dot.</summary>
    private static string Clean(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
        {
            return string.Empty;
        }

        // Emoji and other characters outside the Basic Multilingual Plane are not just unprintable in a
        // name: they are what Windows refuses or mangles, and a supplier's title carries them often.
        var builder = new StringBuilder(source.Length);
        foreach (var rune in source.EnumerateRunes())
        {
            if (!rune.IsAscii && rune.Value >= 0x1F000 && rune.Value <= 0x1FAFF)
            {
                continue;
            }

            if (rune.Value > 0xFFFF)
            {
                continue;
            }

            // A variation selector is what is left of an emoji once its picture is gone: invisible on screen,
            // a stray mark in a file name.
            if (rune.Value >= 0xFE00 && rune.Value <= 0xFE0F)
            {
                continue;
            }

            var character = (char)rune.Value;
            if (char.IsControl(character) || Forbidden.Contains(character))
            {
                builder.Append(' ');
                continue;
            }

            builder.Append(character);
        }

        var text = string.Join(' ', builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        text = text.Trim(' ', '.');
        if (text.Length > MaxStemLength)
        {
            text = text[..MaxStemLength].Trim(' ', '.');
        }

        return text;
    }
}
