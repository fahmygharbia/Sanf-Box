using System.Globalization;
using System.Text.Json;
using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Vision;

/// <summary>
/// Reads the model's JSON answer. A model is a text generator, so the answer may arrive wrapped in a
/// code fence or with a sentence around it: the first JSON object in the text is the answer, and
/// anything that does not parse is a failure rather than a guess.
/// </summary>
public static class VisionJson
{
    public static bool TryRead(string? answer, out IReadOnlyList<VisionProduct> products)
    {
        products = [];

        if (string.IsNullOrWhiteSpace(answer))
        {
            return false;
        }

        var start = answer.IndexOf('{', StringComparison.Ordinal);
        var end = answer.LastIndexOf("}", StringComparison.Ordinal);
        if (start < 0 || end <= start)
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(answer[start..(end + 1)]);
            if (!document.RootElement.TryGetProperty("products", out var list) || list.ValueKind != JsonValueKind.Array)
            {
                return false;
            }

            var read = new List<VisionProduct>();
            foreach (var item in list.EnumerateArray())
            {
                read.Add(new VisionProduct
                {
                    Name = Text(item, "name"),
                    Sku = Text(item, "sku"),
                    Price = Number(item, "price"),
                    Quantity = Integer(item, "quantity"),
                    Confidence = Confidence(item),
                    NameConfidence = FieldConfidence(item, "name"),
                    SkuConfidence = FieldConfidence(item, "sku"),
                    PriceConfidence = FieldConfidence(item, "price"),
                    QuantityConfidence = FieldConfidence(item, "quantity"),
                    Variants = Variants(item),
                    ImageIndexes = Indexes(item),
                });
            }

            products = read;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>The sizes or colours the model listed for one product, each one trimmed and none of them empty.</summary>
    private static IReadOnlyList<string> Variants(JsonElement item)
    {
        if (!item.TryGetProperty("variants", out var variants) || variants.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var read = new List<string>();
        foreach (var entry in variants.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            if (entry.GetString() is { } text && text.Trim() is { Length: > 0 } trimmed)
            {
                read.Add(SanfBox.Domain.Extraction.ArabicText.DigitsToAscii(trimmed));
            }
        }

        return read;
    }

    /// <summary>One field's confidence from the answer's "fields" object, when the model gave one.</summary>
    private static double? FieldConfidence(JsonElement item, string field)
    {
        if (!item.TryGetProperty("fields", out var fields) || fields.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (!fields.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.Number)
        {
            return null;
        }

        var number = value.GetDouble();
        return number is >= 0d and <= 1d ? number : null;
    }

    private static string? Text(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() is { Length: > 0 } text
                ? SanfBox.Domain.Extraction.ArabicText.DigitsToAscii(text.Trim())
                : null
            : null;

    private static decimal? Number(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDecimal(),
            JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
    }

    private static int? Integer(JsonElement item, string name)
    {
        var number = Number(item, name);
        return number is null ? null : (int)Math.Round(number.Value, MidpointRounding.AwayFromZero);
    }

    private static double Confidence(JsonElement item)
    {
        var number = Number(item, "confidence");
        return number is null ? 0 : Math.Clamp((double)number.Value, 0, 1);
    }

    private static IReadOnlyList<int> Indexes(JsonElement item)
    {
        if (!item.TryGetProperty("images", out var images) || images.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var indexes = new List<int>();
        foreach (var value in images.EnumerateArray())
        {
            if (value.ValueKind == JsonValueKind.Number)
            {
                indexes.Add(value.GetInt32());
            }
        }

        return indexes;
    }
}
