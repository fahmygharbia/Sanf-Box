using System.Runtime.CompilerServices;
using System.Text;
using SanfBox.Application.Ports;
using SanfBox.Cli;
using SanfBox.Infrastructure.Images;
using SkiaSharp;

namespace SanfBox.Tests.Images;

/// <summary>
/// The benchmark's shape, proved on three synthetic images rather than on a real supplier's. A benchmark set is a folder
/// and a manifest; running it prints a table with one row per engine. The first case drives the command with a stub reader,
/// so the shape is proved on any machine whether or not an OCR engine is installed; the second drives the same command with
/// the real local engine, so the path a person will actually run is proved where a reader exists and says so plainly where
/// one does not.
///
/// The pictures are drawn here rather than committed: three labels, each with a name, a code and a price in a corner. A
/// binary in the repository would be one more thing to keep in step with the manifest, and a reader of this file can see
/// exactly what the engine is being asked to read.
/// </summary>
public sealed class OcrBenchmarkOverSyntheticImagesTests
{
    private static readonly (string Name, string Sku, string Price)[] Labels =
    [
        ("SHAMPOO COCONUT", "SKU-1040", "40"),
        ("SHAMPOO ARGAN", "SKU-1041", "55"),
        ("SHAMPOO HONEY", "SKU-1042", "65"),
    ];

    [Fact]
    public async Task TheBenchmarkOverThreeSyntheticImagesHasTheShapeItClaims()
    {
        var directory = Set();
        try
        {
            var reader = new StubReader(Labels.Select(label => label.Name).ToList());
            var output = new StringWriter();

            var exit = await OcrBenchCommand.RunAsync(directory, reader, output, TestContext.Current.CancellationToken);
            var text = output.ToString();

            Assert.Equal(0, exit);
            Assert.Contains("benchmark: 3 images from " + directory, text, StringComparison.Ordinal);
            Assert.Contains("| engine | images | name | sku | price | name error rate | seconds/image |", text, StringComparison.Ordinal);

            // One row for the engine, three images, the names read and the fields this reader never states left at zero.
            Assert.Contains("| StubReader | 3 | 3/3 | 0/3 | 0/3 |", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task TheBenchmarkScoresTheLocalEngineOnTheSameThreeImages()
    {
        // The reader answers a missing engine by returning ReaderAvailable = false rather than throwing, so a run with no
        // engine scores every field zero and reads exactly like an engine that found nothing. The probe is the one
        // authority for whether an engine is usable here, the same check the scanned-PDF case asks, and it is asked
        // before the pictures are drawn so a machine without an engine skips this case instead of failing it.
        var options = new ImageReaderOptions { TessdataPrefix = Path.Combine(RepositoryRoot(), "traineddata") };
        var readiness = await new OcrProbe(options).CheckAsync(TestContext.Current.CancellationToken);
        Assert.SkipWhen(
            !readiness.Ready,
            "no usable tesseract here, so the benchmark cannot be run against one: "
            + (readiness.Detail ?? string.Join(", ", readiness.MissingLanguages)));

        var directory = Set();
        try
        {
            var reader = new TesseractProductImageReader(new TesseractOcr(options), new CornerStampDetector(options), options);
            var output = new StringWriter();

            var exit = await OcrBenchCommand.RunAsync(directory, reader, output, TestContext.Current.CancellationToken);
            Assert.Equal(0, exit);

            var text = output.ToString();

            // The table a run produced, kept where a person can read it: the numbers are the point of the command, and a
            // test runner swallows the console.
            var readings = new StringBuilder(text);
            foreach (var file in Directory.GetFiles(directory, "*.png").OrderBy(name => name, StringComparer.Ordinal))
            {
                var reading = await reader.ReadAsync(File.ReadAllBytes(file), null, null, TestContext.Current.CancellationToken);
                readings.AppendLine(Path.GetFileName(file) + " -> name='" + reading.Name + "' text='" + reading.Text + "' sku='" + reading.Sku + "' corner=" + reading.CornerNumber);
            }

            File.WriteAllText(Path.Combine(Path.GetTempPath(), "sanfbox-bench-last.txt"), readings.ToString());

            Assert.Contains("| TesseractProductImageReader | 3 |", text, StringComparison.Ordinal);

            // The code and the corner price are the two fields this reader extracts by rule, and it reads all three of
            // each from clean pictures. The name is left unasserted on purpose: the reader takes the longest line as the
            // name, and on a sparse synthetic label every line comes back as one, so its number here is a real measurement
            // of the heuristic rather than a fact about the harness.
            Assert.Contains("| TesseractProductImageReader | 3 |", text, StringComparison.Ordinal);
            Assert.Contains("| 3/3 | 3/3 |", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>Three drawn labels and the manifest that says what a person reads in each.</summary>
    private static string Set()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sanfbox-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        var manifest = new StringBuilder("[");
        for (var index = 0; index < Labels.Length; index++)
        {
            var (name, sku, price) = Labels[index];
            var file = "label-" + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png";
            File.WriteAllBytes(Path.Combine(directory, file), Label(name, sku, price));

            if (index > 0)
            {
                manifest.Append(',');
            }

            manifest.Append("{\"file\":\"").Append(file)
                .Append("\",\"name\":\"").Append(name)
                .Append("\",\"sku\":\"").Append(sku)
                .Append("\",\"price\":\"").Append(price)
                .Append("\"}");
        }

        File.WriteAllText(Path.Combine(directory, "expected.json"), manifest.Append(']').ToString());
        return directory;
    }

    /// <summary>One label: the name large, the code under it, and the price in the top corner where a printed one sits.</summary>
    private static byte[] Label(string name, string sku, string price)
    {
        using var bitmap = new SKBitmap(900, 600);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var typeface = SKTypeface.FromFamilyName("Noto Sans") ?? SKTypeface.Default;
            using var title = new SKFont(typeface, 72);
            using var body = new SKFont(typeface, 30);
            using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };

            // The name on its own band, the code far below it and the price in the corner: the reader takes the longest
            // line as the name, so a label whose lines merge into one gives it a name with the code inside it.
            canvas.DrawText(name, 60f, 300f, SKTextAlign.Left, title, paint);
            canvas.DrawText(sku, 60f, 560f, SKTextAlign.Left, body, paint);
            canvas.DrawText(price, 850f, 70f, SKTextAlign.Right, body, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>A reader that states the name it was given and nothing else, so the command's shape is what is tested.</summary>
    private sealed class StubReader(IReadOnlyList<string> names) : IProductImageReader
    {
        private int _next;

        public Task<ProductImageReading> ReadAsync(byte[] image, string? postText, int? textUnitsPerCarton, CancellationToken cancellationToken) =>
            Task.FromResult(new ProductImageReading { Name = names[_next++ % names.Count] });
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SanfBox.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("SanfBox.slnx not found above the test output.");
    }
}
