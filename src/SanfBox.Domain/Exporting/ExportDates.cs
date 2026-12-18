using System.Globalization;

namespace SanfBox.Domain.Exporting;

/// <summary>
/// Every date an export prints, in one place. Two rules it exists to keep.
///
/// A date is absolute: a day, a month, a year and a clock time. "Today", "yesterday" and "three days ago" are sentences about
/// when somebody opened the file, not about when the source was read, and a package that says them is wrong the next morning.
///
/// An export's dates are not one fact. When the document was generated, the window it covers, and when each row's source was read
/// are three different moments, and the document says which is which rather than printing one date and letting a reader assume.
///
/// The zone comes from configuration rather than from the host, because a server in another country must not date a merchant's
/// package in its own time, and because two machines rendering the same export must produce the same words.
/// </summary>
public static class ExportDates
{
    /// <summary>The configuration variable that names the zone exports are dated in.</summary>
    public const string ZoneVariable = "SANF_EXPORT_TIMEZONE";

    /// <summary>The zone used when nothing is configured: the merchant's own.</summary>
    public const string FallbackZone = "Africa/Cairo";

    private static readonly CultureInfo Arabic = CultureInfo.GetCultureInfo("ar-EG");

    /// <summary>The zone this process dates exports in, from configuration or the merchant's own.</summary>
    public static TimeZoneInfo Zone => ZoneFor(Environment.GetEnvironmentVariable(ZoneVariable));

    /// <summary>
    /// The zone an id names. An id this machine does not know falls back to the merchant's own rather than throwing inside a
    /// build: a package dated in the right zone with a note is better than a package that never gets written, and the fallback is
    /// the same value the product ships with.
    /// </summary>
    public static TimeZoneInfo ZoneFor(string? id)
    {
        var wanted = string.IsNullOrWhiteSpace(id) ? FallbackZone : id.Trim();
        if (TimeZoneInfo.TryFindSystemTimeZoneById(wanted, out var zone))
        {
            return zone;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(FallbackZone, out var fallback)
            ? fallback
            : throw new InvalidOperationException($"neither {wanted} nor {FallbackZone} is a time zone this machine knows");
    }

    private const string ArabicIndic = "٠١٢٣٤٥٦٧٨٩";

    /// <summary>
    /// The digits an Arabic page reads. The culture alone does not give them: .NET formats ar-EG with Latin digits, so every
    /// export written so far printed "17 ديسمبر 2026" beside a screen that printed "١٧ ديسمبر ٢٠٢٦" - one product, two number
    /// systems. The folding is here rather than in each writer so no writer can forget it.
    /// </summary>
    public static string Digits(string value) =>
        string.Create(value.Length, value, static (buffer, text) =>
        {
            for (var index = 0; index < text.Length; index++)
            {
                var character = text[index];
                buffer[index] = character is >= '0' and <= '9' ? ArabicIndic[character - '0'] : character;
            }
        });

    /// <summary>A day and a clock time in the export's zone, in the digits an Arabic page reads.</summary>
    public static string At(DateTimeOffset instant, TimeZoneInfo zone) =>
        Digits(TimeZoneInfo.ConvertTime(instant, zone).ToString("d MMMM yyyy، h:mm tt", Arabic));

    /// <summary>The day alone, for a window's two ends: a window is days, not moments.</summary>
    public static string Day(DateTimeOffset instant, TimeZoneInfo zone) =>
        Digits(TimeZoneInfo.ConvertTime(instant, zone).ToString("d MMMM yyyy", Arabic));

    /// <summary>The days a package covers.</summary>
    /// <summary>
    /// The days a document covers, as one sentence. It carries a right-to-left mark at each end, and that is not decoration: a spreadsheet
    /// renderer that lays the sentence out itself draws the Arabic-Indic digits of this line on top of one another without it, while the
    /// same sentence with Latin digits draws cleanly and the same sentence with the mark draws cleanly too. Five throwaway workbooks
    /// settled that the digits are the variable and the mark is the remedy (evidence/SP-015-trial.md); the character is invisible in the
    /// Word document, in the PDF and in the cell, so the sentence reads the same everywhere and draws correctly in all three.
    /// </summary>
    public static string Window(DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone) =>
        $"\u200fمن {Day(from, zone)} إلى {Day(to, zone)}\u200f";

    /// <summary>When the document was written - the export's own date, never a row's.</summary>
    public static string Generated(DateTimeOffset at, TimeZoneInfo zone) => $"اتبنى {At(at, zone)}";
}
