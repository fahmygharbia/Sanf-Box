using SupplierPack.Domain.Catalogue;
using SupplierPack.Domain.Channels;
using SupplierPack.Domain.Posts;

namespace SupplierPack.Tests.Documents;

internal static class PackFixture
{
    internal static SupplierPackDocument Document()
    {
        Assert.True(ChannelHandle.TryCreate("kidsworldstore", out var handle, out _));
        var identity = new SupplierIdentity(
            handle,
            "مكتب عالم الاطفال للجملة - Kids World",
            "مكتب جملة لمستلزمات والعاب الاطفال\nللتواصل 01278706667",
            [new SupplierContact(ContactKind.Phone, "+201278706667"), new SupplierContact(ContactKind.Username, "@kidsworldstore")],
            null,
            4450);

        var post = new ChannelPost(handle, 6547, DateTimeOffset.UtcNow, "اسكوتر للاطفال", []);
        var products = new List<ProductEntry>
        {
            new()
            {
                Position = 1,
                Post = post,
                Name = "اسكوتر للاطفال",
                UnitPrice = new Money(1000m, "EGP"),
                UnitsPerCarton = 12,
                NameSource = FieldSource.Text,
                Status = DataStatus.Text,
                RepostCount = 3,
                SourcePostIds = [6547, 6540, 6530],
            },
            new()
            {
                Position = 2,
                Post = post,
                Name = null,
                Status = DataStatus.ImageOnly,
                RepostCount = 1,
                SourcePostIds = [6530],
            },
        };

        return new SupplierPackDocument(
            identity,
            products,
            new PackStats { PostsRead = 56, PostsWithText = 50, PostsWithoutText = 6, Products = 2, DuplicatesCollapsed = 4 },
            ChannelPostWindow.LastDays(DateTimeOffset.UtcNow, 20),
            DateTimeOffset.UtcNow,
            "EGP");
    }
}
