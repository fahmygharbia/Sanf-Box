using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using SanfBox.Application.Ports;
using SanfBox.Domain.Extraction;

namespace SanfBox.Infrastructure.Images;

/// <summary>One image with the fields a person read out of it, which is what an engine is scored against.</summary>
public sealed record BenchmarkCase(string File, string? Name, string? Sku, string? Price);

/// <summary>How one engine did on one field: how many images stated it, and how many it read exactly.</summary>
public sealed record BenchmarkField(string Field, int Stated, int Exact)
{
    public double Accuracy => Stated == 0 ? 0d : (double)Exact / Stated;
}

/// <summary>One engine's run over the whole set.</summary>
public sealed record BenchmarkResult(
    string Engine,
    int Images,
    double Seconds,
    IReadOnlyList<BenchmarkField> Fields,
    double NameErrorRate)
{
    /// <summary>Average time per image, which is what a pack of a hundred posts feels like.</summary>
    public double SecondsPerImage => Images == 0 ? 0d : Seconds / Images;
}

/// <summary>
/// A reproducible comparison of OCR engines over a fixed set of images, so a claim about reading quality is a number
/// somebody can re-run rather than an impression. It spends nothing by itself: the set is local, the engines are local,
/// and an engine that is not installed is reported as not installed instead of being quietly left out.
///
/// The scoring is deliberately harsh in one direction and generous in another. A field the image does not state is not
/// counted at all - an engine is not wrong for not inventing a value - but a field it states wrongly is wrong, and a
/// name is scored by character error rate so a nearly-right name is not the same as a right one.
/// </summary>
public static class OcrBenchmark
{
    /// <summary>The manifest a benchmark set is described by: one entry per image, with what a person read in it.</summary>
    public static IReadOnlyList<BenchmarkCase> Manifest(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var list = root.ValueKind == JsonValueKind.Array
            ? root
            : root.TryGetProperty("images", out var images) && images.ValueKind == JsonValueKind.Array
                ? images
                : throw new JsonException("the manifest has no images array");

        var cases = new List<BenchmarkCase>();
        foreach (var item in list.EnumerateArray())
        {
            var file = Text(item, "file") ?? throw new JsonException("an image entry has no file");
            cases.Add(new BenchmarkCase(file, Text(item, "name"), Text(item, "sku"), Text(item, "price")));
        }

        return cases;
    }

    /// <summary>Scores one engine's readings against the manifest, in the manifest's order.</summary>
    public static BenchmarkResult Score(string engine, IReadOnlyList<BenchmarkCase> cases, IReadOnlyList<ProductImageReading> readings, TimeSpan took)
    {
        ArgumentNullException.ThrowIfNull(engine);
        ArgumentNullException.ThrowIfNull(cases);
        ArgumentNullException.ThrowIfNull(readings);

        if (readings.Count != cases.Count)
        {
            throw new ArgumentException($"expected {cases.Count} readings, got {readings.Count}", nameof(readings));
        }

        var nameStated = 0;
        var nameExact = 0;
        var nameError = 0d;
        var skuStated = 0;
        var skuExact = 0;
        var priceStated = 0;
        var priceExact = 0;

        for (var index = 0; index < cases.Count; index++)
        {
            var expected = cases[index];
            var read = readings[index];

            if (expected.Name is { Length: > 0 } expectedName)
            {
                nameStated++;
                var readName = ArabicText.Normalize(read.Name);
                var wantedName = ArabicText.Normalize(expectedName);
                if (readName.Length > 0 && readName == wantedName)
                {
                    nameExact++;
                }

                nameError += ErrorRate(wantedName, readName);
            }

            if (expected.Sku is { Length: > 0 } expectedSku)
            {
                skuStated++;
                if (ArabicText.Normalize(read.Sku) == ArabicText.Normalize(expectedSku))
                {
                    skuExact++;
                }
            }

            if (expected.Price is { Length: > 0 } expectedPrice)
            {
                priceStated++;
                // The price a reader produces is a corner number or a text field; both are compared as the same digits.
                var readPrice = read.CornerNumber?.ToString(CultureInfo.InvariantCulture) ?? Digits(read.Text);
                if (readPrice is { Length: > 0 } && readPrice == Digits(expectedPrice))
                {
                    priceExact++;
                }
            }
        }

        return new BenchmarkResult(
            engine,
            cases.Count,
            took.TotalSeconds,
            [
                new BenchmarkField("name", nameStated, nameExact),
                new BenchmarkField("sku", skuStated, skuExact),
                new BenchmarkField("price", priceStated, priceExact),
            ],
            nameStated == 0 ? 0d : nameError / nameStated);
    }

    /// <summary>The benchmark as a table a person can read, one row per engine.</summary>
    public static string Table(IReadOnlyList<BenchmarkResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);

        var builder = new StringBuilder();
        builder.AppendLine("| engine | images | name | sku | price | name error rate | seconds/image |");
        builder.AppendLine("|---|---|---|---|---|---|---|");
        foreach (var result in results)
        {
            builder.Append("| ").Append(result.Engine)
                .Append(" | ").Append(result.Images.ToString(CultureInfo.InvariantCulture))
                .Append(" | ").Append(Percent(result.Fields[0]))
                .Append(" | ").Append(Percent(result.Fields[1]))
                .Append(" | ").Append(Percent(result.Fields[2]))
                .Append(" | ").Append(result.NameErrorRate.ToString("P1", CultureInfo.InvariantCulture))
                .Append(" | ").Append(result.SecondsPerImage.ToString("F2", CultureInfo.InvariantCulture))
                .AppendLine(" |");
        }

        return builder.ToString();
    }

    /// <summary>Levenshtein distance over the longer string's length: 0 is perfect, 1 is nothing right.</summary>
    public static double ErrorRate(string wanted, string read)
    {
        if (wanted.Length == 0)
        {
            return read.Length == 0 ? 0d : 1d;
        }

        var previous = new int[read.Length + 1];
        var current = new int[read.Length + 1];
        for (var column = 0; column <= read.Length; column++)
        {
            previous[column] = column;
        }

        for (var row = 1; row <= wanted.Length; row++)
        {
            current[0] = row;
            for (var column = 1; column <= read.Length; column++)
            {
                var cost = wanted[row - 1] == read[column - 1] ? 0 : 1;
                current[column] = Math.Min(
                    Math.Min(current[column - 1] + 1, previous[column] + 1),
                    previous[column - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return (double)previous[read.Length] / Math.Max(wanted.Length, read.Length);
    }

    private static string Percent(BenchmarkField field) =>
        field.Stated == 0 ? "—" : field.Exact.ToString(CultureInfo.InvariantCulture) + "/" + field.Stated.ToString(CultureInfo.InvariantCulture);

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() is { Length: > 0 } text ? text.Trim() : null
            : null;

    private static string Digits(string? text) => text is null ? string.Empty : new string([.. ArabicText.DigitsToAscii(text).Where(char.IsDigit)]);
}
