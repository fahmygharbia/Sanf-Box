namespace SupplierPack.Application.Ports;

/// <summary>Everything one picture contributed. Nothing here is a price: prices come from text only.</summary>
public sealed record ProductImageReading
{
    public string? Text { get; init; }

    public string? Name { get; init; }

    public string? Sku { get; init; }

    public int? CornerNumber { get; init; }

    public CornerNumberVerdict Verdict { get; init; }

    public int? UnitsPerCarton { get; init; }

    public string? ContentHash { get; init; }

    public ulong? PerceptualHash { get; init; }

    public bool ReaderAvailable { get; init; }

    /// <summary>True when the picture carried text that was read and then thrown away as implausible.</summary>
    public bool NameRejected { get; init; }
}
