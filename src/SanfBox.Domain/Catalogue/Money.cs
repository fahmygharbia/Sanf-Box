using System.Globalization;

namespace SanfBox.Domain.Catalogue;

/// <summary>
/// An amount and the currency it is in. The currency is nullable on purpose: a source that does not say what
/// currency a price is in has not told us it is EGP, and assuming would put a wrong number in front of a buyer.
/// </summary>
public readonly record struct Money
{
    public Money(decimal amount, string? currency)
    {
        if (amount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "a price cannot be negative");
        }

        if (currency is not null && (currency.Length != 3 || !currency.All(character => character is >= 'A' and <= 'Z')))
        {
            throw new ArgumentException("a currency is three capital letters, or absent", nameof(currency));
        }

        Amount = amount;
        Currency = currency;
    }

    public decimal Amount { get; }

    /// <summary>Three capital letters, or null when the source did not say.</summary>
    public string? Currency { get; }

    /// <summary>
    /// True when this is a price a buyer can act on: a known amount above zero in a known currency. Zero is not a
    /// price, and an absent price is not zero - they are different facts and this keeps them apart.
    /// </summary>
    public bool IsKnown => Currency is not null && Amount > 0m;

    public override string ToString() =>
        Amount.ToString("0.##", CultureInfo.InvariantCulture) + " " + (Currency ?? "(currency not stated)");
}
