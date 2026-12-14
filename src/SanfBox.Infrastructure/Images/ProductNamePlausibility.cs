namespace SanfBox.Infrastructure.Images;

/// <summary>
/// Decides whether text read off a product picture is a product name at all. OCR happily returns runs
/// of punctuation, logo fragments and single letters; printing those in a catalogue is worse than
/// printing nothing, so they are refused and the row goes to a person instead.
/// </summary>
public static class ProductNamePlausibility
{
    public static bool IsAcceptable(string? line) => IsAcceptable(Clean(line), out _);

    /// <summary>Trims the scraps OCR leaves at the ends, then judges what is left.</summary>
    public static string? Clean(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return null;
        }

        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (words.Count > 0 && words[^1].Count(char.IsLetter) < 2)
        {
            words.RemoveAt(words.Count - 1);
        }

        while (words.Count > 0 && words[0].Count(char.IsLetter) < 2)
        {
            words.RemoveAt(0);
        }

        return words.Count == 0 ? null : string.Join(' ', words);
    }

    public static bool IsAcceptable(string? line, out string? cleaned)
    {
        cleaned = Clean(line);
        if (cleaned is null)
        {
            return false;
        }

        var trimmed = cleaned;
        if (trimmed.Length is < 4 or > 80)
        {
            return false;
        }

        var letters = trimmed.Count(char.IsLetter);
        var digits = trimmed.Count(char.IsDigit);
        var punctuation = trimmed.Count(character => !char.IsLetterOrDigit(character) && !char.IsWhiteSpace(character));

        if (letters < 4)
        {
            return false;
        }

        if (punctuation * 2 > letters)
        {
            return false;
        }

        if (digits > letters)
        {
            return false;
        }

        var words = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return false;
        }

        var longWords = words.Count(word => word.Count(char.IsLetter) >= 3);
        if (longWords == 0)
        {
            return false;
        }

        var singleCharacterWords = words.Count(word => word.Length == 1);
        if (singleCharacterWords > 1)
        {
            return false;
        }

        // A line of mostly two-letter scraps reads as noise ("nw ee nn Nt aay"), not a product.
        return longWords * 2 >= words.Length;
    }
}
