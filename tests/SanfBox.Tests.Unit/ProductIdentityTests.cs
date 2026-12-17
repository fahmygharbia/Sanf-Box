using SanfBox.Domain.Catalogue;

namespace SanfBox.Tests.Unit;

/// <summary>
/// What the owner settled: a product always has a name, and its identity is its supplier plus that name. Two suppliers can write
/// the same name and they stay two products, because the only difference that matters is the supplier.
/// </summary>
public sealed class ProductIdentityTests
{
    [Fact]
    public void TheSameNameFromTwoSuppliersIsTwoProducts()
    {
        var one = ProductIdentity.For("supplier-1", "شامبو جوز الهند");
        var two = ProductIdentity.For("supplier-2", "شامبو جوز الهند");

        Assert.NotEqual(one, two);
    }

    [Fact]
    public void TheSameSupplierAndNameIsOneProductHoweverItWasTyped()
    {
        var plain = ProductIdentity.For("supplier-1", "شامبو جوز الهند");

        Assert.Equal(plain, ProductIdentity.For(" supplier-1 ", "  شامبو   جوز الهند "));
        Assert.Equal(plain, ProductIdentity.For("SUPPLIER-1", "شامبو جوز الهند"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AProductWithNoNameIsRefusedRatherThanStoredNameless(string? title)
    {
        var refused = Assert.Throws<ArgumentException>(() => ProductIdentity.For("supplier-1", title));
        Assert.Contains("name", refused.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AProductWithNoSupplierIsRefusedToo()
    {
        Assert.Throws<ArgumentException>(() => ProductIdentity.For("  ", "شامبو"));
    }
}
