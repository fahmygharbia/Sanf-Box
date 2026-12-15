using SanfBox.Application.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>One supplier's built pack, with the signal that decides whether it is still good.</summary>
public sealed class PackCache
{
    public required string Id { get; set; }

    public SupplierKind Kind { get; set; }

    public required string Value { get; set; }

    /// <summary>The newest post id at the time of the pull, or null when there was no cheap signal.</summary>
    public string? Signal { get; set; }

    public int ProductCount { get; set; }

    /// <summary>The summary the screen reads, so a cache hit still shows the rows.</summary>
    public required string SummaryJson { get; set; }

    public required byte[] Docx { get; set; }

    public required byte[] Pdf { get; set; }

    public DateTimeOffset BuiltAt { get; set; }
}
