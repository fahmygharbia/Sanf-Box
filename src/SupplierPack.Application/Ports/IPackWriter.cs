using SupplierPack.Domain.Catalogue;

namespace SupplierPack.Application.Ports;

public enum PackFormat
{
    Docx,
    Pdf,
}

public interface IPackWriter
{
    Task<byte[]> WriteAsync(
        SupplierPackDocument document,
        IReadOnlyDictionary<string, byte[]> pictures,
        PackFormat format,
        CancellationToken cancellationToken);
}
