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
        "  sanfbox --ocr-bench <dir>   Compare the local readers over a benchmark set\n"
        + "                              <dir>/expected.json: [{\"file\":\"a.jpg\",\"name\":\"…\",\"sku\":\"…\",\"price\":\"40\"}]\n";

    public static async Task<int> RunAsync(string directory, IProductImageReader reader, TextWriter output, CancellationToken cancellationToken)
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

        var result = OcrBenchmark.Score(reader.GetType().Name, cases, readings, clock.Elapsed);
        output.WriteLine("benchmark: " + cases.Count.ToString(CultureInfo.InvariantCulture) + " images from " + directory);
        output.WriteLine(OcrBenchmark.Table([result]));
        output.WriteLine(
            "name error rate is Levenshtein over the longer string, so a nearly-right name is not a right one. "
            + "A field the image does not state is not counted at all.");
        return 0;
    }
}
