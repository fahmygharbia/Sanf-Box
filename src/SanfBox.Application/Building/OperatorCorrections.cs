using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Extraction;

namespace SanfBox.Application.Building;

/// <summary>One correction that was refused, and why. A refusal is reported rather than skipped: a person who typed a
/// value has to learn that it did not land, or they will believe the pack says something it does not.</summary>
public sealed record CorrectionRefusal(string Field, string Value, string Why);

/// <summary>
/// Puts a person's corrections onto a row. Only the fields the row actually has can be corrected, and a value that does
/// not fit its field is refused with a reason instead of being written as text: a carton count of "about 12" in a
/// numeric column is the kind of plausible-but-wrong value this whole program exists to keep out.
/// </summary>
public static class OperatorCorrections
{
    /// <summary>Fields a correction may name. Anything else is refused, so a typo cannot invent a field.</summary>
    public static IReadOnlyList<string> Fields { get; } = ["Name", "Sku", "UnitsPerCarton", "UnitPrice", "Category"];

    /// <summary>The row with the corrections applied, and the ones that could not be applied.</summary>
    public static (ProductEntry Row, IReadOnlyList<CorrectionRefusal> Refused) Apply(ProductEntry row, OperatorState state)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(state);

        var refused = new List<CorrectionRefusal>();
        var corrected = row;

        foreach (var (field, value) in state.Corrections)
        {
            switch (field.ToUpperInvariant())
            {
                case "NAME":
                    corrected = corrected with { Name = value, NameSource = FieldSource.Manual };
                    break;

                case "SKU":
                    corrected = corrected with { Sku = value };
                    break;

                case "CATEGORY":
                    corrected = corrected with { Category = value };
                    break;

                case "UNITSPERCARTON":
                    if (int.TryParse(value.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var units) && units > 0)
                    {
                        corrected = corrected with { UnitsPerCarton = units, UnitsPerCartonSource = FieldSource.Manual };
                    }
                    else
                    {
                        refused.Add(new CorrectionRefusal(field, value, "عدد في الكرتونة لازم يكون رقم صحيح أكبر من صفر"));
                    }

                    break;

                case "UNITPRICE":
                    if (TryPrice(value, out var price))
                    {
                        corrected = corrected with { UnitPrice = price };
                    }
                    else
                    {
                        refused.Add(new CorrectionRefusal(field, value, "السعر لازم يكون قيمة وبعدها العملة، زي 240 EGP: سعر بلا عملة قيمة مجهولة"));
                    }

                    break;

                default:
                    refused.Add(new CorrectionRefusal(field, value, "الحقل ده مش من حقول الصنف: " + string.Join("، ", Fields)));
                    break;
            }
        }

        return (corrected, refused);
    }

    /// <summary>"240 EGP", "240.5 ج.م": an amount and a currency, both required, because half a price is no price.</summary>
    private static bool TryPrice(string value, out Money price)
    {
        price = default;

        var parts = value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
        {
            return false;
        }

        var amount = ArabicText.DigitsToAscii(parts[0]).Replace(',', '.');
        if (!decimal.TryParse(amount, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var number) || number <= 0m)
        {
            return false;
        }

        var currency = CurrencyWords.FromWord(parts[1]) ?? (parts[1].Length == 3 ? parts[1].ToUpperInvariant() : null);
        if (currency is null)
        {
            return false;
        }

        price = new Money(number, currency);
        return true;
    }
}
