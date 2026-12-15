using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A supplier's post can carry an emoji the bundled fonts have no glyph for. That used to abort a finished
/// build at the last step, after the whole channel had already been read and paid for.
/// </summary>
public sealed class FontSafeTests
{
    [Fact]
    public void An_emoji_is_dropped_and_the_words_around_it_are_kept()
    {
        var cleaned = FontSafe.Text("سنتر محمود الباشا لانجيري 👙 مقاس كبير");

        Assert.DoesNotContain("👙", cleaned, StringComparison.Ordinal);
        Assert.Contains("سنتر محمود الباشا لانجيري", cleaned, StringComparison.Ordinal);
        Assert.Contains("مقاس كبير", cleaned, StringComparison.Ordinal);
    }

    [Fact]
    public void Arabic_latin_digits_and_punctuation_survive_untouched()
    {
        const string text = "طقم سكاكين FJ-6530 — 250 جنيه (12 قطعة)";

        Assert.Equal(text, FontSafe.Text(text));
    }

    [Fact]
    public void A_zero_width_joiner_and_a_variation_selector_go()
    {
        Assert.Equal("اب", FontSafe.Text("ا\u200dب"));
        Assert.Equal("1", FontSafe.Text("1\ufe0f"));
    }

    [Fact]
    public void A_supplier_title_with_an_emoji_still_produces_both_files()
    {
        // The exact case that killed the build: the channel is called with a bikini emoji in its own name.
        var document = Document("طقم سكاكين", "سنتر محمود الباشا لانجيري 👙");

        var pdf = new PdfPackWriter().Write(document, new Dictionary<string, byte[]>());
        var docx = new DocxPackWriter().Write(document, new Dictionary<string, byte[]>());

        Assert.True(pdf.Length > 1000);
        Assert.True(docx.Length > 1000);
    }

    [Fact]
    public void Both_files_are_written_when_a_product_name_carries_an_emoji()
    {
        var document = Document("سنتر محمود الباشا لانجيري 👙");

        var pdf = new PdfPackWriter().Write(document, new Dictionary<string, byte[]>());
        var docx = new DocxPackWriter().Write(document, new Dictionary<string, byte[]>());

        Assert.True(pdf.Length > 1000);
        Assert.True(docx.Length > 1000);
    }

    private static SanfBoxDocument Document(string productName, string supplierTitle = "ماركت سوريا")
    {
        Assert.True(ChannelHandle.TryCreate("dayoody", out var handle, out _));
        var post = new ChannelPost(
            handle,
            36364,
            new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero),
            "طقم سكاكين",
            [new PostMedia(MediaKind.Photo, "https://example.invalid/p.jpg", 0)]);

        var supplier = new SupplierIdentity(handle, supplierTitle, "عن القناة", [], null, null);

        var product = new ProductEntry
        {
            Position = 1,
            Post = post,
            Name = productName,
            Sku = "FJ-6530",
            UnitPrice = new Money(250m, "EGP"),
            UnitsPerCarton = 12,
            ImageUrl = "https://example.invalid/p.jpg",
            Status = DataStatus.Text,
        };

        return new SanfBoxDocument(
            supplier,
            [product],
            new PackStats { PostsRead = 1, PostsWithText = 1, Products = 1 },
            ChannelPostWindow.LastDays(new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero), 30, 40),
            new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero),
            "EGP");
    }
}
