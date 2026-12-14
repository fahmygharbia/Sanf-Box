namespace SupplierPack.Application.Ports;

public interface IProductImageReader
{
    Task<ProductImageReading> ReadAsync(
        byte[] image,
        string? postText,
        int? textUnitsPerCarton,
        CancellationToken cancellationToken);
}
