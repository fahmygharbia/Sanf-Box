using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Ports;

public enum PackFormat
{
    Docx,
    Pdf,
}

public interface IPackWriter
{
    Task<byte[]> WriteAsync(
        SanfBoxDocument document,
        IReadOnlyDictionary<string, byte[]> pictures,
        PackFormat format,
        CancellationToken cancellationToken);
}
