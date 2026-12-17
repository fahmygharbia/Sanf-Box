using SanfBox.Domain.Packaging;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The one rule that reads a package's formats. A format this product cannot write is dropped rather than stored and ignored, the
/// same format twice is stored once, and the order the product lists them wins over the order the request used - so two requests
/// asking for the same set produce the same record, and a stored draft reads the same whichever way it was asked for. Nothing
/// usable left is a refusal, not an empty draft: a package with no format can deliver nothing.
/// </summary>
public sealed class PackageFormatTests
{
    [Fact]
    public void AFormatThisProductCannotWriteIsDropped()
    {
        Assert.Equal(new[] { "pdf" }, PackageFormats.Normalise(["pdf", "zip"]));
    }

    [Fact]
    public void TheSameFormatTwiceIsStoredOnce()
    {
        Assert.Equal(new[] { "pdf", "xlsx" }, PackageFormats.Normalise(["pdf", "xlsx", "pdf"]));
    }

    [Fact]
    public void CaseAndSpacesDoNotMakeASecondFormat()
    {
        Assert.Equal(new[] { "docx" }, PackageFormats.Normalise([" DOCX ", "docx"]));
    }

    [Fact]
    public void TheProductsOrderWinsOverTheOrderTheRequestUsed()
    {
        Assert.Equal(new[] { "pdf", "xlsx" }, PackageFormats.Normalise(["xlsx", "PDF"]));
    }

    [Fact]
    public void EveryKnownFormatSurvivesInTheProductsOrder()
    {
        Assert.Equal(PackageFormats.Known, PackageFormats.Normalise(["xlsx", "docx", "pdf"]));
    }

    [Fact]
    public void AnEmptyListIsARefusal()
    {
        Assert.Null(PackageFormats.Normalise([]));
    }

    [Fact]
    public void OnlyFormatsThisProductCannotWriteIsARefusal()
    {
        Assert.Null(PackageFormats.Normalise(["zip", "csv"]));
    }

    [Fact]
    public void BlankEntriesAreNotAFormat()
    {
        Assert.Null(PackageFormats.Normalise(["  ", ""]));
    }

    [Fact]
    public void NoFormatsAtAllIsARefusalToo()
    {
        Assert.Null(PackageFormats.Normalise(null));
    }
}

/// <summary>
/// The key a draft's version is counted under. It is never null, which is the whole point: a nullable supplier column left SQL
/// Server's filtered index and Postgres's null-distinct one each letting the same version exist twice, and not in the same way.
/// </summary>
public sealed class PackageSupplierKeyTests
{
    [Fact]
    public void ASupplierIsItsOwnKey()
    {
        Assert.Equal("supplier-1", PackageSupplierKey.For("supplier-1"));
    }

    [Fact]
    public void TheEverySupplierDraftCarriesAFixedKeyOfItsOwn()
    {
        Assert.Equal(PackageSupplierKey.EverySupplier, PackageSupplierKey.For(null));
        Assert.Equal(PackageSupplierKey.EverySupplier, PackageSupplierKey.For("   "));
    }

    [Fact]
    public void ASupplierKeyIsTrimmedRatherThanStoredWithItsSpaces()
    {
        Assert.Equal("supplier-1", PackageSupplierKey.For(" supplier-1 "));
    }

    [Fact]
    public void TheFixedKeyIsNotASupplierId()
    {
        // If it were, an every-supplier draft and a supplier's draft would share a version count and the index would refuse the
        // second one. A supplier id is an id; this is a marker, and it says so.
        Assert.Equal("*", PackageSupplierKey.EverySupplier);
    }
}
