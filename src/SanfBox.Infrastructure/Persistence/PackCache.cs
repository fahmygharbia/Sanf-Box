using SanfBox.Application.Suppliers;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>One supplier's built pack, with the signal that decides whether it is still good.</summary>
public sealed class PackCache
{
    public required string Id { get; set; }

    public SupplierKind Kind { get; set; }

    /// <summary>
    /// The account whose build produced this pack. A cached pack is one person's document, so a download is answered
    /// for that account and nobody else. Null on rows written before the column existed, and a null owner fails closed.
    /// </summary>
    public string? AccountId { get; set; }

    public required string Value { get; set; }

    /// <summary>The newest post id at the time of the pull, or null when there was no cheap signal.</summary>
    public string? Signal { get; set; }

    public int ProductCount { get; set; }

    /// <summary>
    /// How many pictures the built pack carries, so the image ceiling can be checked at the export. Null means nobody recorded it, which is
    /// the state of every row written before this column existed; zero means the build produced no pictures.
    /// </summary>
    public int? ImageCount { get; set; }

    /// <summary>The summary the screen reads, so a cache hit still shows the rows.</summary>
    public required string SummaryJson { get; set; }

    public required byte[] Docx { get; set; }

    public required byte[] Pdf { get; set; }

    public DateTimeOffset BuiltAt { get; set; }

    /// <summary>The id the session served this pack under, so a download still works after a restart.</summary>
    public string? PackId { get; set; }

    /// <summary>Where the finished Word file is on disk. The bytes are not kept in this row.</summary>
    public string? DocxPath { get; set; }

    /// <summary>The workbook on disk. Null on a row written before the workbook existed, which is why it is nullable.</summary>
    public string? XlsxPath { get; set; }

    /// <summary>Where the finished PDF is on disk.</summary>
    public string? PdfPath { get; set; }
}
