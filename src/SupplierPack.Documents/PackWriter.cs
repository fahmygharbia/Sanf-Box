using SupplierPack.Application.Ports;
using SupplierPack.Domain.Catalogue;

namespace SupplierPack.Documents;

public sealed class PackWriter : IPackWriter
{
    public Task<byte[]> WriteAsync(
        SupplierPackDocument document,
        IReadOnlyDictionary<string, byte[]> pictures,
        PackFormat format,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(pictures);

        return Task.FromResult(format switch
        {
            PackFormat.Docx => new DocxPackWriter().Write(document, pictures),
            PackFormat.Pdf => new PdfPackWriter().Write(document, pictures),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format."),
        });
    }
}
