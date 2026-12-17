using SanfBox.Application.Refresh;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Tests.Sources;

/// <summary>
/// Which sources a periodic pass may read. Every rule here is a refusal, so each test states what must not happen: a hidden
/// supplier is not read, a denied source is not read, a handle that cannot be parsed is not read, and a paused source is
/// handed to the pass marked paused rather than dropped, because "somebody switched it off" and "nobody listed it" are
/// different answers and the operator sees the difference.
/// </summary>
public sealed class RefreshTargetListTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);

    private static SupplierSource Source(string value, SourceStatus status = SourceStatus.Qualified, SourceKind kind = SourceKind.TelegramChannel) =>
        new(kind, value, status, null, null);

    private static DirectoryEntry Supplier(SupplierVisibility visibility, params SupplierSource[] sources) =>
        new("sup-" + visibility, "متجر", visibility, sources, [], null, null);

    [Fact]
    public void AVisibleQualifiedChannelIsATarget()
    {
        var targets = RefreshTargetList.From([Supplier(SupplierVisibility.Visible, Source("jokergomla"))], Now);

        Assert.Equal("jokergomla", Assert.Single(targets).Handle.Value);
        Assert.False(targets[0].Paused);
    }

    [Fact]
    public void AHiddenSupplierContributesNothing()
    {
        var targets = RefreshTargetList.From(
            [Supplier(SupplierVisibility.Hidden, Source("jokergomla")), Supplier(SupplierVisibility.Visible, Source("othershop"))],
            Now);

        Assert.Equal("othershop", Assert.Single(targets).Handle.Value);
    }

    [Fact]
    public void ADeniedSourceIsNotATargetAtAll()
    {
        var targets = RefreshTargetList.From([Supplier(SupplierVisibility.Visible, Source("deniedshop", SourceStatus.Denied))], Now);

        Assert.Empty(targets);
    }

    /// <summary>A paused source is still a target: the pass reports it as paused, which a person can see and undo.</summary>
    [Fact]
    public void APausedSourceIsATargetMarkedPaused()
    {
        var targets = RefreshTargetList.From([Supplier(SupplierVisibility.Visible, Source("offshop", SourceStatus.Paused))], Now);

        Assert.True(Assert.Single(targets).Paused);
    }

    [Fact]
    public void ASourceKindTheReaderCannotReadIsNotATarget()
    {
        var targets = RefreshTargetList.From(
            [Supplier(SupplierVisibility.Visible, Source("shop", kind: SourceKind.Website), Source("channelshop"))],
            Now);

        Assert.Equal("channelshop", Assert.Single(targets).Handle.Value);
    }

    [Fact]
    public void AHandleThatCannotBeParsedIsNotATarget()
    {
        var targets = RefreshTargetList.From([Supplier(SupplierVisibility.Visible, Source("not a handle at all"))], Now);

        Assert.Empty(targets);
    }

    [Fact]
    public void EveryChannelOfASupplierIsItsOwnTarget()
    {
        var targets = RefreshTargetList.From(
            [Supplier(SupplierVisibility.Visible, Source("oneshop"), Source("twoshop"))],
            Now);

        Assert.Equal(["oneshop", "twoshop"], targets.Select(target => target.Handle.Value).Order());
    }
}
