namespace SanfBox.Application.Ports;

/// <summary>One picture on its way to a vision model, with the type the model needs to be told.</summary>
public sealed record VisionImage(byte[] Bytes, string MimeType)
{
    public static VisionImage Jpeg(byte[] bytes) => new(bytes, "image/jpeg");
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
    string Name { get; }

    Task<VisionReading> ReadAsync(
        IReadOnlyList<VisionImage> images,
        string? postText,
        CancellationToken cancellationToken);
}
