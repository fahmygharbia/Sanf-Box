using Microsoft.Extensions.Configuration;
using SanfBox.Api;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The two settings a buyer reads. No default ships: an empty value is a refusal that names what is missing, never a placeholder,
/// because a buyer would act on a placeholder and nobody would know it was invented.
/// </summary>
public sealed class PilotSettingsTests
{
    private static PilotSettings Read(Dictionary<string, string?> values) =>
        PilotSettings.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection(values).Build());

    [Fact]
    public void NothingSetMeansNothingIsReadyAndBothAreNamed()
    {
        var settings = Read([]);

        Assert.False(settings.IsReady);
        Assert.Equal(2, settings.Missing.Count);
        Assert.Contains("مكان تحويل الفلوس", settings.Missing);
        Assert.Contains("عنوان الدعم", settings.Missing);
    }

    [Fact]
    public void WhitespaceIsNotAValue()
    {
        var settings = Read(new()
        {
            [PilotSettings.MoneyDestinationKey] = "   ",
            [PilotSettings.SupportAddressKey] = "",
        });

        Assert.False(settings.IsReady);
        Assert.Equal(2, settings.Missing.Count);
    }

    [Fact]
    public void OneMissingIsNamedOnItsOwn()
    {
        var settings = Read(new() { [PilotSettings.MoneyDestinationKey] = "بنك مصر — حساب 1234" });

        Assert.False(settings.IsReady);
        Assert.Equal(["عنوان الدعم"], settings.Missing);
    }

    [Fact]
    public void BothSetAndTheBuyersPageMayExist()
    {
        var settings = Read(new()
        {
            [PilotSettings.MoneyDestinationKey] = "بنك مصر — حساب 1234",
            [PilotSettings.SupportAddressKey] = "help@example.com",
        });

        Assert.True(settings.IsReady);
        Assert.Empty(settings.Missing);
    }
}
