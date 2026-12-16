namespace SanfBox.Domain.Extraction;

/// <summary>What happened to a price the model read off a picture.</summary>
public enum PicturePriceVerdict
{
    /// <summary>The picture's price is used: nothing better exists and it does not look like a code.</summary>
    Use,

    /// <summary>The caption already priced the product, and a caption beats a picture.</summary>
    CaptionHasOne,

    /// <summary>There was no price to consider.</summary>
    NoPrice,

    /// <summary>The same digits are the product's own code, so the model read the code as a price.</summary>
    LooksLikeTheCode,

    /// <summary>The model was not sure enough of what it read.</summary>
    NotSureEnough,
}

/// <summary>The verdict, and which price a row should carry.</summary>
public sealed record PicturePriceDecision(PicturePriceVerdict Verdict, decimal? Amount, string Reason)
{
    /// <summary>True when a person has to look at the row before its price is trusted.</summary>
    public bool NeedsReview => Verdict is PicturePriceVerdict.LooksLikeTheCode or PicturePriceVerdict.NotSureEnough;
}

/// <summary>
/// A price printed on a picture is usable, but only as evidence rather than as a guess. The old rule refused every
/// picture price outright, which threw away real ones; the opposite - trusting the model - invents prices out of
/// product codes, which is the failure the plan names. The rule here is narrow in both directions: a caption's price
/// always wins, a model that says it is unsure is not believed, and digits that are the product's own code are the
/// code and not a price. What is left is used, and the row says where it came from.
/// </summary>
public static class PicturePrice
{
    public static PicturePriceDecision Decide(
        decimal? fromPicture,
        double confidence,
        double confidenceFloor,
        decimal? fromCaption,
        string? sku)
    {
        if (fromCaption is { } caption)
        {
            return new PicturePriceDecision(PicturePriceVerdict.CaptionHasOne, caption, "السعر من كلام البوست.");
        }

        if (fromPicture is not { } picture)
        {
            return new PicturePriceDecision(PicturePriceVerdict.NoPrice, null, "مفيش سعر في البوست ولا في الصورة.");
        }

        if (confidence < confidenceFloor)
        {
            return new PicturePriceDecision(
                PicturePriceVerdict.NotSureEnough,
                null,
                "الموديل مش متأكد من السعر اللي قراه في الصورة.");
        }

        if (LooksLikeTheCode(picture, sku))
        {
            return new PicturePriceDecision(
                PicturePriceVerdict.LooksLikeTheCode,
                null,
                "الرقم اللي في الصورة هو كود المنتج نفسه، مش سعره.");
        }

        return new PicturePriceDecision(PicturePriceVerdict.Use, picture, "السعر مكتوب على الصورة.");
    }

    /// <summary>
    /// True when the number is the product's own code. Compared as digit runs so "40" and "040" are the same code,
    /// and so a code like "SKU-40" is caught without treating a price of 400 as the code 40.
    /// </summary>
    private static bool LooksLikeTheCode(decimal price, string? sku)
    {
        if (string.IsNullOrWhiteSpace(sku))
        {
            return false;
        }

        var digits = Normalise(Digits(ArabicText.DigitsToAscii(price.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))));
        if (digits.Length == 0)
        {
            return false;
        }

        // A supplier writes a code in Arabic-Indic or Persian digits as often as in ASCII, and a model copies what it
        // sees. Both sides are compared as ASCII digits, so "SKU-٤٠" is the code 40 and not a different code.
        return Runs(ArabicText.DigitsToAscii(sku)).Select(Normalise).Any(run => run == digits);
    }

    private static IEnumerable<string> Runs(string text)
    {
        var current = new System.Text.StringBuilder();
        foreach (var character in text)
        {
            if (char.IsDigit(character))
            {
                current.Append(character);
                continue;
            }

            if (current.Length > 0)
            {
                yield return current.ToString();
                current.Clear();
            }
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }

    private static string Digits(string text) => new([.. text.Where(char.IsDigit)]);

    /// <summary>"040" and "40" are the same code: a leading zero is how codes are written, not a different number.</summary>
    private static string Normalise(string digits) => digits.TrimStart('0') is { Length: > 0 } trimmed ? trimmed : "0";
}
