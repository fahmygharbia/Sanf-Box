using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;

namespace SanfBox.Infrastructure.Documents;

public sealed class PackWriter : IPackWriter
{
    public Task<byte[]> WriteAsync(
        SanfBoxDocument document,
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
