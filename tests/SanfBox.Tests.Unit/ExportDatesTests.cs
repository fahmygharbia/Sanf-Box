using SanfBox.Domain.Exporting;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The one rule every date on an export goes through. What it must hold: a date is absolute and carries a clock time, the digits
/// are the ones an Arabic page reads, the same instant reads differently in two zones because the zone is the operator's and not
/// the host's, and an export's own date is never printed as if it were the date a source was read.
/// </summary>
public sealed class ExportDatesTests
{
    private static readonly DateTimeOffset Winter = new(2026, 12, 17, 18, 4, 0, TimeSpan.Zero);

    /// <summary>A July instant, because Cairo is on summer time then and the offset is not a constant.</summary>
    private static readonly DateTimeOffset Summer = new(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);

    private static readonly TimeZoneInfo Cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");

    [Fact]
    public void ADateIsADayAMonthAYearAndAClockTime()
    {
        var written = ExportDates.At(Winter, Cairo);

        Assert.Contains("ديسمبر", written, StringComparison.Ordinal);
        Assert.Contains("٢٠٢٦", written, StringComparison.Ordinal);
        Assert.Contains("٨:٠٤", written, StringComparison.Ordinal);
    }

    [Fact]
    public void TheDigitsAreTheOnesAnArabicPageReads()
    {
        var written = ExportDates.At(Winter, Cairo);

        Assert.DoesNotContain(written, character => character is >= '0' and <= '9');
    }

    [Fact]
    public void TheSameInstantReadsDifferentlyInTwoZones()
    {
        var here = ExportDates.At(Winter, Cairo);
        var there = ExportDates.At(Winter, TimeZoneInfo.Utc);

        Assert.NotEqual(here, there);
        Assert.Contains("٦:٠٤", there, StringComparison.Ordinal);
        Assert.Contains("٨:٠٤", here, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOffsetFollowsTheCalendarRatherThanAConstant()
    {
        // Cairo is two hours ahead of UTC in winter and three in summer; a rule that added a fixed number would be wrong for
        // half the year, and the export would date every summer package an hour early.
        Assert.Contains("١٠:٠٠", ExportDates.At(Summer, TimeZoneInfo.Utc), StringComparison.Ordinal);
        Assert.Contains("١:٠٠", ExportDates.At(Summer, Cairo), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownZoneFallsBackToTheMerchantsOwn()
    {
        Assert.Equal(Cairo.Id, ExportDates.ZoneFor("Mars/Olympus").Id);
        Assert.Equal(Cairo.Id, ExportDates.ZoneFor(null).Id);
        Assert.Equal(Cairo.Id, ExportDates.ZoneFor("  ").Id);
    }

    [Fact]
    public void TheZoneCanBeConfigured()
    {
        var previous = Environment.GetEnvironmentVariable(ExportDates.ZoneVariable);
        try
        {
            Environment.SetEnvironmentVariable(ExportDates.ZoneVariable, "UTC");
            Assert.Equal(TimeZoneInfo.Utc.Id, ExportDates.Zone.Id);

            Environment.SetEnvironmentVariable(ExportDates.ZoneVariable, "Africa/Cairo");
            Assert.Equal(Cairo.Id, ExportDates.Zone.Id);
        }
        finally
        {
            Environment.SetEnvironmentVariable(ExportDates.ZoneVariable, previous);
        }
    }

    [Fact]
    public void NothingOnAnExportIsRelative()
    {
        var written = ExportDates.Window(Winter.AddDays(-7), Winter, Cairo) + " " + ExportDates.Generated(Winter, Cairo);

        Assert.DoesNotContain("اليوم", written, StringComparison.Ordinal);
        Assert.DoesNotContain("امبارح", written, StringComparison.Ordinal);
        Assert.DoesNotContain("منذ", written, StringComparison.Ordinal);
        Assert.DoesNotContain("دلوقتي", written, StringComparison.Ordinal);
    }

    /// <summary>
    /// The window sentence carries its direction, and carries nothing else hidden. A mark at each end is what makes a spreadsheet draw the
    /// Arabic-Indic digits apart instead of on top of one another; a mark anywhere else, or a second control character, would be a change
    /// to the sentence that nobody asked for.
    /// </summary>
    [Fact]
    public void TheWindowSentenceCarriesItsDirectionAndNothingElseHidden()
    {
        var window = ExportDates.Window(Winter.AddDays(-7), Winter, Cairo);

        Assert.Equal('\u200f', window[0]);
        Assert.Equal('\u200f', window[^1]);
        Assert.Equal(2, window.Count(character => character == '\u200f'));
        Assert.DoesNotContain(window[1..^1], character => char.IsControl(character) || character == '\u200e');
    }

    [Fact]
    public void AWindowIsTwoDaysAndTheGenerationIsItsOwnFact()
    {
        var window = ExportDates.Window(Winter.AddDays(-7), Winter, Cairo);
        var generated = ExportDates.Generated(Winter, Cairo);

        Assert.StartsWith("\u200fمن ", window, StringComparison.Ordinal);
        Assert.Contains(" إلى ", window, StringComparison.Ordinal);
        Assert.EndsWith("\u200f", window, StringComparison.Ordinal);
        Assert.StartsWith("اتبنى ", generated, StringComparison.Ordinal);
        Assert.Contains("٨:٠٤", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("اتبنى", window, StringComparison.Ordinal);
    }
}
