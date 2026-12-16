using System.Diagnostics;
using System.Globalization;
using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Images;

namespace SanfBox.Cli;

/// <summary>
/// The benchmark command: a directory of images plus an expected.json manifest goes in, a table of numbers comes out.
/// Nothing here reaches the network and nothing spends: the images are local, the engines are local, and the run is
/// meant to be repeated by anyone who wants to check the claim.
/// </summary>
public static class OcrBenchCommand
{
    public const string Usage =
        "  sanfbox --ocr-bench <dir>   Score the local reader over a benchmark set, with no key and no network\n"
        + "  sanfbox --ocr-bench <dir> --ocr-bench-vision\n"
        + "                              Also score the vision reader. THIS SPENDS MONEY PER REQUEST.\n"
        + "                              <dir>/expected.json: [{\"file\":\"a.jpg\",\"name\":\"…\",\"sku\":\"…\",\"price\":\"40\"}]\n";

    /// <summary>The line printed before a run that can spend, so nobody starts one by accident.</summary>
    public const string SpendingNotice =
        "note: the vision reader is included in this run and it spends money per request. Nothing else in the suite or CI runs it.";

    public static async Task<int> RunAsync(
        string directory,
        IProductImageReader reader,
        TextWriter output,
        CancellationToken cancellationToken,
        IProductVisionReader? vision = null)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(output);

        var manifest = Path.Combine(directory, "expected.json");
        if (!File.Exists(manifest))
        {
            output.WriteLine("no expected.json in " + directory + ": a benchmark set states what a person read in each image.");
            return 2;
        }

        IReadOnlyList<BenchmarkCase> cases;
        try
        {
            cases = OcrBenchmark.Manifest(await File.ReadAllTextAsync(manifest, cancellationToken).ConfigureAwait(false));
        }
        catch (System.Text.Json.JsonException error)
        {
            output.WriteLine("expected.json could not be read: " + error.Message);
            return 2;
        }

        if (vision is not null)
        {
            output.WriteLine(SpendingNotice);
        }

        var readings = new List<ProductImageReading>(cases.Count);
        var clock = Stopwatch.StartNew();
        foreach (var item in cases)
        {
            var path = Path.Combine(directory, item.File);
            if (!File.Exists(path))
            {
                output.WriteLine("missing image: " + item.File);
                return 2;
            }

            var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            readings.Add(await reader.ReadAsync(bytes, null, null, cancellationToken).ConfigureAwait(false));
        }

        clock.Stop();

        var results = new List<BenchmarkResult>
        {
            OcrBenchmark.Score(reader.GetType().Name, cases, readings, clock.Elapsed),
        };

        if (vision is not null)
        {
            // The same cases, read by the model instead. Its reading has no corner number, so the price is compared
            // from whatever price the model reported.
            var modelReadings = new List<ProductImageReading>(cases.Count);
            var modelClock = Stopwatch.StartNew();
            foreach (var item in cases)
            {
                var bytes = await File.ReadAllBytesAsync(Path.Combine(directory, item.File), cancellationToken).ConfigureAwait(false);
                var reading = await vision
                    .ReadAsync([new VisionImage(bytes, Mime(item.File))], null, cancellationToken)
                    .ConfigureAwait(false);

                var product = reading.Products.FirstOrDefault();
                modelReadings.Add(product is null
                    ? new ProductImageReading()
                    : new ProductImageReading
                    {
                        Name = product.Name,
                        Sku = product.Sku,
                        Text = product.Price?.ToString(CultureInfo.InvariantCulture),
                    });
            }

            modelClock.Stop();
            results.Add(OcrBenchmark.Score(vision.Name, cases, modelReadings, modelClock.Elapsed));
        }

        output.WriteLine("benchmark: " + cases.Count.ToString(CultureInfo.InvariantCulture) + " images from " + directory);
        output.WriteLine(OcrBenchmark.Table(results));
        output.WriteLine(
            "name error rate is Levenshtein over the longer string, so a nearly-right name is not a right one. "
            + "A field the image does not state is not counted at all.");
        return 0;
    }

    private static string Mime(string file) =>
        Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg",
        };
}
