using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Ports;

public enum PackFormat
{
    Docx,
    Pdf,

    /// <summary>
    /// A workbook a merchant can filter. The plan asks for SKU and category as columns of their own rather than one combined
    /// label, because filtering is the whole reason to hand over a sheet instead of a document.
    /// </summary>
    Xlsx,
}

public interface IPackWriter
{
    Task<byte[]> WriteAsync(
        SanfBoxDocument document,
        IReadOnlyDictionary<string, byte[]> pictures,
        PackFormat format,
        CancellationToken cancellationToken);
}
