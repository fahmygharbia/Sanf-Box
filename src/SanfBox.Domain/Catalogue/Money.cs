using System.Globalization;

namespace SanfBox.Domain.Catalogue;

public readonly record struct Money(decimal Amount, string Currency)
{
    public override string ToString() => Amount.ToString("0.##", CultureInfo.InvariantCulture) + " " + Currency;
}
