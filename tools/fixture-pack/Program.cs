// Writes the package the capture pass delivers to a buyer.
//
// The buyer's page must show a file the pack writer actually produced - a hand-made fixture would prove nothing, because the point of
// the page is that the buyer receives what was sold. The writer takes a document, and nothing in the product builds one without a
// provider read, so this tool builds a small document in code and writes it through the same writer the console uses. Its output is
// committed beside it, so the capture job does not need a build or a provider: run this again to regenerate it.
//
//   dotnet run --project tools/fixture-pack
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Infrastructure.Documents;

var now = new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2));
var handle = ChannelHandle.ForWebsite("sample-supplier.example");
var supplier = new SupplierIdentity(handle, "مورد تجريبي للعرض", "مورد للعرض في نسخة تجريبية", [], null, null);

var products = new List<ProductEntry>
{
    Row(1, "شاي كشري ٢٥٠ جرام", "TEA-250", 48m, 576m, 12, 40),
    Row(2, "بن مطحون ٥٠٠ جرام", "COF-500", 125m, 1500m, 12, 24),
    Row(3, "سكر ١ كيلو", "SUG-1K", 32m, 384m, 12, 96),
};

var document = new SanfBoxDocument(
    supplier,
    products,
    new PackStats { PostsRead = 1, PostsWithText = 1, Products = products.Count },
    ChannelPostWindow.LastDays(now, 7),
    now,
    "EGP")
{
    Mode = PackMode.Vision,
};

var bytes = new XlsxPackWriter().Write(document);
var target = Path.Combine("frontend", "e2e", "fixtures", "sample-pack.xlsx");
Directory.CreateDirectory(Path.GetDirectoryName(target)!);
await File.WriteAllBytesAsync(target, bytes);
Console.WriteLine($"wrote {target} ({bytes.Length} bytes, {products.Count} products)");

ProductEntry Row(int position, string name, string sku, decimal unit, decimal carton, int perCarton, int available) => new()
{
    Position = position,
    Post = new ChannelPost(handle, position, now.AddDays(-1), name, []),
    Name = name,
    Sku = sku,
    Quantity = available,
    UnitPrice = new Money(unit, "EGP"),
    CartonPrice = new Money(carton, "EGP"),
    UnitsPerCarton = perCarton,
    NameSource = FieldSource.Text,
    UnitsPerCartonSource = FieldSource.Text,
};
