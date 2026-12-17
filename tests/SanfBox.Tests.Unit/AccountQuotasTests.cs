using SanfBox.Application.Settings;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The account's finite limits. What matters is that none of them can be unlimited: absent means the default, absurd means the nearest end
/// of the range, and a negative can never become a larger allowance than zero would.
/// </summary>
public sealed class AccountQuotasTests
{
    [Fact]
    public void EveryDefaultIsFiniteAndInsideItsOwnRange()
    {
        var defaults = AccountQuotas.Default;

        Assert.InRange(defaults.Sources, AccountQuotas.MinSources, AccountQuotas.MaxSources);
        Assert.InRange(defaults.Rows, AccountQuotas.MinRows, AccountQuotas.MaxRows);
        Assert.InRange(defaults.Images, AccountQuotas.MinImages, AccountQuotas.MaxImages);
        Assert.InRange(defaults.ExportsPerHour, AccountQuotas.MinExportsPerHour, AccountQuotas.MaxExportsPerHour);
        Assert.InRange(defaults.ParallelBuilds, AccountQuotas.MinParallelBuilds, AccountQuotas.MaxParallelBuilds);
        Assert.True(defaults.AreDefaults);
    }

    [Fact]
    public void NothingConfiguredFallsBackToTheDefaultsRatherThanToUnlimited()
    {
        Assert.Equal(AccountQuotas.Default, AccountQuotas.For(null, null, null, null, null));
    }

    [Fact]
    public void AnAbsurdValueBecomesTheNearestEndOfItsRange()
    {
        var quotas = AccountQuotas.For(sources: int.MaxValue, rows: -5, images: -1, exportsPerHour: 100000, parallelBuilds: 0);

        Assert.Equal(AccountQuotas.MaxSources, quotas.Sources);
        Assert.Equal(AccountQuotas.MinRows, quotas.Rows);
        Assert.Equal(AccountQuotas.MinImages, quotas.Images);
        Assert.Equal(AccountQuotas.MaxExportsPerHour, quotas.ExportsPerHour);
        Assert.Equal(AccountQuotas.MinParallelBuilds, quotas.ParallelBuilds);
        Assert.False(quotas.AreDefaults);
    }

    [Fact]
    public void AValueInsideItsRangeIsKeptExactly()
    {
        var quotas = AccountQuotas.For(120, 800, 40, 6, 3);

        Assert.Equal(120, quotas.Sources);
        Assert.Equal(800, quotas.Rows);
        Assert.Equal(40, quotas.Images);
        Assert.Equal(6, quotas.ExportsPerHour);
        Assert.Equal(3, quotas.ParallelBuilds);
    }
}
