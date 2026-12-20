using SanfBox.Api;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A body can carry a number that parses but names nothing: "2" for a visibility that has two members. The route
/// must refuse it, and the reading rule must fail closed if it ever got past the door. Both halves are checked here,
/// because either one alone leaves the hole open.
/// </summary>
public sealed class RequestEnumTests
{
    [Fact]
    public void APostedVisibilityOfTwoIsRefusedAtTheRoute()
    {
        Assert.False(RequestEnums.TryParseDefined<SupplierVisibility>("2", out _));
        Assert.False(RequestEnums.TryParseDefined<SupplierVisibility>("-1", out _));
        Assert.False(RequestEnums.TryParseDefined<SupplierVisibility>("", out _));
        Assert.False(RequestEnums.TryParseDefined<SupplierVisibility>(null, out _));
    }

    [Fact]
    public void TheKnownVisibilitiesStillParse()
    {
        Assert.True(RequestEnums.TryParseDefined<SupplierVisibility>("Visible", out var visible));
        Assert.Equal(SupplierVisibility.Visible, visible);

        Assert.True(RequestEnums.TryParseDefined<SupplierVisibility>("1", out var byNumber));
        Assert.Equal(SupplierVisibility.Visible, byNumber);

        Assert.True(RequestEnums.TryParseDefined<SupplierVisibility>("hidden", out var hidden));
        Assert.Equal(SupplierVisibility.Hidden, hidden);
    }

    [Fact]
    public void AnUndefinedValueThatSomehowReachedTheDomainReadsNothing()
    {
        // The route refuses "2"; this is the second line of defence for the same value already in a row.
        var supplier = new Supplier(
            "s-undefined",
            "shop",
            (SupplierVisibility)2,
            [new SupplierSource(SourceKind.TelegramChannel, "shop", SourceStatus.Qualified, null, DateTimeOffset.UnixEpoch)],
            [],
            null,
            null);

        Assert.Empty(supplier.ReadableSources(null, DateTimeOffset.UnixEpoch));
        Assert.False(supplier.UsableBy(null, DateTimeOffset.UnixEpoch));
        Assert.False(supplier.InDirectory);
    }

    [Fact]
    public void TheSourceEnumsAreGuardedTheSameWay()
    {
        Assert.False(RequestEnums.TryParseDefined<SourceKind>("9", out _));
        Assert.False(RequestEnums.TryParseDefined<SourceStatus>("9", out _));
        Assert.True(RequestEnums.TryParseDefined<SourceKind>("Website", out var kind));
        Assert.Equal(SourceKind.Website, kind);
    }
}
