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

        // The one boundary: whatever produced this document, no writer below ever sees a character the
        // bundled fonts cannot draw. A supplier's own title carries emoji as often as a product name does.
        document = FontSafe.Document(document);

        return Task.FromResult(format switch
        {
            PackFormat.Docx => new DocxPackWriter().Write(document, pictures),
            PackFormat.Pdf => new PdfPackWriter().Write(document, pictures),
            PackFormat.Xlsx => new XlsxPackWriter().Write(document),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format."),
        });
    }
}
