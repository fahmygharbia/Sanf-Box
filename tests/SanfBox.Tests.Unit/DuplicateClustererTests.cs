using SanfBox.Domain.Deduplication;

namespace SanfBox.Tests.Unit;

public sealed class DuplicateClustererTests
{
    [Fact]
    public void IdenticalBytesCollapseEvenWhenTheHashDiffers()
    {
        var images = new List<ImageIdentity>
        {
            new(1, "abc", null) { Supplier = "shop-a" },
            new(2, "abc", null) { Supplier = "shop-a" },
            new(3, "zzz", null) { Supplier = "shop-a" },
        };

        var groups = DuplicateClusterer.Cluster(images);

        Assert.Equal(2, groups.Count);
        Assert.Contains(groups, group => group.Count == 2 && group.Contains(1) && group.Contains(2));
        Assert.Contains(groups, group => group.Count == 1 && group[0] == 3);
    }

    [Fact]
    public void NearIdenticalPicturesCollapseWithinTheDistance()
    {
        var images = new List<ImageIdentity>
        {
            new(10, null, new PerceptualHash(0b1111_0000UL)) { Supplier = "shop-a" },
            new(11, null, new PerceptualHash(0b1111_0001UL)) { Supplier = "shop-a" },
            new(12, null, new PerceptualHash(0xFFFF_FFFF_FFFF_0000UL)) { Supplier = "shop-a" },
        };

        var groups = DuplicateClusterer.Cluster(images, maxDistance: 4);

        Assert.Equal(2, groups.Count);
        Assert.Contains(groups, group => group.Count == 2 && group.Contains(10) && group.Contains(11));
    }

    [Fact]
    public void TheSamePhotoFromTwoSuppliersIsTwoOffersAndNeverOneProduct()
    {
        // SP-009's line read as the plan's author reads it: two sellers offering the same stock photo are two offers.
        // A merge across them would put one seller's price under another seller's product.
        var images = new List<ImageIdentity>
        {
            new(1, "abc", null) { Supplier = "shop-a" },
            new(2, "abc", null) { Supplier = "shop-b" },
        };

        var groups = DuplicateClusterer.Cluster(images);

        Assert.Equal(2, groups.Count);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void APictureWithNoSupplierNeverMergesWithAnother(string? supplier)
    {
        // The handler stamps the supplier from the channel handle, which is a struct: a caller that skips the front-end
        // check hands over an empty one. An empty value is a missing identity, not a shared key - treating it as shared
        // would merge every supplier into one, which is the rule this milestone exists to keep.
        var images = new List<ImageIdentity>
        {
            new(1, "abc", null) { Supplier = supplier },
            new(2, "abc", null) { Supplier = supplier },
        };

        var groups = DuplicateClusterer.Cluster(images);

        Assert.Equal(2, groups.Count);
    }

    [Fact]
    public void TheSamePhotoFromOneSupplierStillCollapses()
    {
        var images = new List<ImageIdentity>
        {
            new(1, "abc", null) { Supplier = "shop-a" },
            new(2, "abc", null) { Supplier = "shop-a" },
        };

        var groups = DuplicateClusterer.Cluster(images);

        Assert.Single(groups);
    }

    [Fact]
    public void ANearIdenticalPhotoFromTwoSuppliersIsAlsoTwoOffers()
    {
        var images = new List<ImageIdentity>
        {
            new(10, null, new PerceptualHash(0b1111_0000UL)) { Supplier = "shop-a" },
            new(11, null, new PerceptualHash(0b1111_0001UL)) { Supplier = "shop-b" },
        };

        var groups = DuplicateClusterer.Cluster(images, maxDistance: 4);

        Assert.Equal(2, groups.Count);
    }

    [Fact]
    public void DifferentProductsStayApart()
    {
        var images = new List<ImageIdentity>
        {
            new(20, null, new PerceptualHash(0x0000_0000_0000_0000UL)) { Supplier = "shop-a" },
            new(21, null, new PerceptualHash(0xFFFF_FFFF_FFFF_FFFFUL)) { Supplier = "shop-a" },
        };

        var groups = DuplicateClusterer.Cluster(images, maxDistance: 8);

        Assert.Equal(2, groups.Count);
    }

    [Fact]
    public void OnePostWithTwoPicturesJoinsBothNeighbourhoods()
    {
        var images = new List<ImageIdentity>
        {
            new(30, null, new PerceptualHash(0x0000_0000_0000_0000UL)) { Supplier = "shop-a" },
            new(30, null, new PerceptualHash(0xFFFF_FFFF_FFFF_FFFFUL)) { Supplier = "shop-a" },
            new(31, null, new PerceptualHash(0x0000_0000_0000_0001UL)) { Supplier = "shop-a" },
            new(32, null, new PerceptualHash(0xFFFF_FFFF_FFFF_FFFEUL)) { Supplier = "shop-a" },
        };

        var groups = DuplicateClusterer.Cluster(images, maxDistance: 4);

        Assert.Single(groups);
        Assert.Equal(3, groups[0].Count);
    }
}
