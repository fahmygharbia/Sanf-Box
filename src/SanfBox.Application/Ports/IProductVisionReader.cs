namespace SanfBox.Application.Ports;

/// <summary>One picture on its way to a vision model, with the type the model needs to be told.</summary>
public sealed record VisionImage(byte[] Bytes, string MimeType)
{
    public static VisionImage Jpeg(byte[] bytes) => new(bytes, "image/jpeg");
}

/// <summary>A field a model reports its own confidence for.</summary>
public enum VisionField
{
    Name,
    Sku,
    Price,
    Quantity,
}

/// <summary>One product a model read out of a post, with how sure it says it is.</summary>
public sealed record VisionProduct
{
    public string? Name { get; init; }

    public string? Sku { get; init; }

    public decimal? Price { get; init; }

    public int? Quantity { get; init; }

    /// <summary>0 to 1, as the model reports it. Below the review floor the row is not trusted.</summary>
    public double Confidence { get; init; }

    /// <summary>How sure the model is of each field, when it says so. Absent means the entry's own confidence.</summary>
    public double? NameConfidence { get; init; }

    public double? SkuConfidence { get; init; }

    public double? PriceConfidence { get; init; }

    public double? QuantityConfidence { get; init; }

    /// <summary>
    /// One field's own confidence. A model that reads a name plainly and guesses at a price says so per field, and a
    /// single number for the whole entry cannot carry that: a sure name next to a guessed price would either be
    /// thrown away with it or trust the guess.
    /// </summary>
    public double ConfidenceOf(VisionField field) => field switch
    {
        VisionField.Name => NameConfidence ?? Confidence,
        VisionField.Sku => SkuConfidence ?? Confidence,
        VisionField.Price => PriceConfidence ?? Confidence,
        VisionField.Quantity => QuantityConfidence ?? Confidence,
        _ => Confidence,
    };

    /// <summary>
    /// The sizes, colours or pack sizes this one product comes in, as the model read them. One product with three
    /// sizes is one row with three variants, not three rows: three rows would be three products the supplier does
    /// not sell.
    /// </summary>
    public IReadOnlyList<string> Variants { get; init; } = [];

    /// <summary>Which of the post's pictures the model says this product appears in, by position.</summary>
    public IReadOnlyList<int> ImageIndexes { get; init; } = [];
}

/// <summary>What one post's pictures and text came back as.</summary>
public sealed record VisionReading
{
    public required IReadOnlyList<VisionProduct> Products { get; init; }

    /// <summary>The model that answered, so a pack can say where its reading came from.</summary>
    public required string Model { get; init; }

    /// <summary>True when the provider refused for quota, which is the signal to fall back.</summary>
    public bool QuotaExhausted { get; init; }

    /// <summary>Why the reading is empty, when it is.</summary>
    public string? Failure { get; init; }

    public static VisionReading Failed(string model, string failure, bool quotaExhausted = false) =>
        new() { Products = [], Model = model, Failure = failure, QuotaExhausted = quotaExhausted };
}

/// <summary>
/// Reads one post as a whole: all of its pictures and its text in a single request, so the quota is
/// spent per post rather than per picture. The model answers which products the post holds, and says
/// nothing it is not sure of.
/// </summary>
public interface IProductVisionReader
{
    /// <summary>What this reader is called in a log or on a pack: it may include the model.</summary>
    string Name { get; }

    /// <summary>
    /// The provider this reader bills to, stable across model changes: "gemini", "cloudflare". The daily ceiling is per
    /// provider, not per model - otherwise choosing a different model inside the same day would hand out a fresh
    /// allowance, and the limit would be a suggestion. Defaults to the name for a reader that has only one.
    /// </summary>
    string Provider => Name;

    Task<VisionReading> ReadAsync(
        IReadOnlyList<VisionImage> images,
        string? postText,
        CancellationToken cancellationToken);
}
