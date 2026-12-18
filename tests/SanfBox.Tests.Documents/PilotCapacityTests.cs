using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Exporting;
using SanfBox.Domain.Posts;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Documents;

/// <summary>
/// The bounded capacity and cost test: a pack of a stated size, built through the same writer the product uses, timed and measured.
///
/// It is not a benchmark suite and it does not run by default - a timing in the unit suite is a flaky test waiting to happen. It runs when
/// <c>SANF_CAPACITY=1</c> is set, the way the database tests run when a connection string is, and it prints a table a person can read.
/// The numbers it printed on the machine this was written on are in docs/commercial/evidence/SP-017-capacity.md, with what they do not cover.
///
/// Nothing here reaches the network, starts a database or spends anything: the rows are generated, the images are absent on purpose (so the
/// number is the cost of the documents and the archive, not of downloading pictures), and the files are written to a temporary directory.
/// </summary>
public sealed class PilotCapacityTests
{
    private static readonly int[] Sizes = [100, 1_000, 5_000];

    [Fact]
    public async Task APackOfAStatedSizeIsBuiltAndMeasured()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("SANF_CAPACITY"), "1", StringComparison.Ordinal))
        {
            Assert.Skip("SANF_CAPACITY is not set: a timing run is asked for, not taken by default.");
        }

        var cancellationToken = TestContext.Current.CancellationToken;
        var writer = new PackWriter();
        var output = Path.Combine(Path.GetTempPath(), "sanfbox-capacity");
        Directory.CreateDirectory(output);

        // The table goes to a file as well as the console: a test runner swallows console output, and a number nobody can read is not a result.
        var report = Path.Combine(output, "report.tsv");
        await File.WriteAllTextAsync(report, "rows\tformat\tms\tmib_allocated\tfile_kib\tzip_kib\n", cancellationToken);
        async Task Row(string line) => await File.AppendAllTextAsync(report, line + "\n", cancellationToken);

        Console.WriteLine("rows\tformat\tms\tmib_in\tdocx_kib\tpdf_kib\txlsx_kib\tzip_kib");

        foreach (var size in Sizes)
        {
            var document = Document(size);
            var bytes = new List<(string Name, byte[] Bytes)>();

            foreach (var format in new[] { PackFormat.Docx, PackFormat.Pdf, PackFormat.Xlsx })
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                var before = GC.GetTotalAllocatedBytes(precise: true);
                var watch = Stopwatch.StartNew();
                var file = await writer.WriteAsync(document, new Dictionary<string, byte[]>(), format, cancellationToken);
                watch.Stop();
                var allocated = (GC.GetTotalAllocatedBytes(precise: true) - before) / 1024d / 1024d;

                var name = $"pack-{size}.{format.ToString().ToLowerInvariant()}";
                await File.WriteAllBytesAsync(Path.Combine(output, name), file, cancellationToken);
                bytes.Add((name, file));

                Console.WriteLine($"{size}\t{format}\t{watch.ElapsedMilliseconds}\t{allocated:F1}\t{file.Length / 1024}");
                await Row($"{size}\t{format}\t{watch.ElapsedMilliseconds}\t{allocated:F1}\t{file.Length / 1024}\t0");
            }

            var manifest = PackManifest.For(
                $"capacity-{size}",
                document.Supplier.Title,
                document.Supplier.Handle.Value,
                version: null,
                document.GeneratedAt,
                bytes.Select(file => PackManifest.Entry(file.Name, Path.GetExtension(file.Name).TrimStart('.'), file.Bytes)).ToList(),
                limitations: []);

            var manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var zipWatch = Stopwatch.StartNew();
            var archive = PackArchive.Zip(manifestJson, bytes.ToArray());
            zipWatch.Stop();
            await File.WriteAllBytesAsync(Path.Combine(output, $"pack-{size}.zip"), archive, cancellationToken);
            Console.WriteLine($"{size}\tzip\t{zipWatch.ElapsedMilliseconds}\t0\t0\t0\t0\t{archive.Length / 1024}");
            await Row($"{size}\tzip\t{zipWatch.ElapsedMilliseconds}\t0\t{archive.Length / 1024}\t{archive.Length / 1024}");

            // Read it back: an archive nobody can open is not a pack, and the check is cheap next to the build.
            using var reopened = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
            Assert.Equal(bytes.Count + 1, reopened.Entries.Count);
        }

        Console.WriteLine($"peak working set\t{Process.GetCurrentProcess().PeakWorkingSet64 / 1024d / 1024d:F0} MiB");
        await Row($"peak_working_set_mib\t{Process.GetCurrentProcess().PeakWorkingSet64 / 1024d / 1024d:F0}");
    }

    /// <summary>
    /// A document of the stated size, with the fields a real read fills: a name, a code, a unit price, a carton price, a status, and a
    /// source post per row. The text is Arabic because that is what the writer lays out, and the code is Latin because that is what a code is.
    /// </summary>
    private static SanfBoxDocument Document(int rows)
    {
        Assert.True(ChannelHandle.TryCreate("tarekwholesale", out var handle, out _));
        var identity = new SupplierIdentity(
            handle,
            "توريد طارق للجملة",
            "توريد مواد غذائية وبقالة\nللتواصل 01000000000",
            [new SupplierContact(ContactKind.Phone, "+201000000000")],
            null,
            4450);

        var products = new List<ProductEntry>(rows);
        for (var i = 1; i <= rows; i++)
        {
            var post = new ChannelPost(handle, 6000 + i, DateTimeOffset.UtcNow, $"منتج رقم {i}", []);
            products.Add(new ProductEntry
            {
                Position = i,
                Post = post,
                Name = $"منتج رقم {i} للبيع بالجملة",
                Sku = $"SKU-{i:D5}",
                UnitPrice = new Money(10m + (i % 90), "EGP"),
                CartonPrice = new Money((10m + (i % 90)) * 12, "EGP"),
                UnitsPerCarton = 12,
                NameSource = FieldSource.Text,
                UnitsPerCartonSource = FieldSource.Text,
                Status = DataStatus.Text,
                RepostCount = 0,
                SourcePostIds = [post.Id],
            });
        }

        return new SanfBoxDocument(
            identity,
            products,
            new PackStats { PostsRead = rows, PostsWithText = rows, PostsWithoutText = 0, Products = rows, DuplicatesCollapsed = 0 },
            ChannelPostWindow.LastDays(DateTimeOffset.UtcNow, 20),
            DateTimeOffset.UtcNow,
            "EGP");
    }
}
