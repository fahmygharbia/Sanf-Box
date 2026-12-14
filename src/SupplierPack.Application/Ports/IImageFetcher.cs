namespace SupplierPack.Application.Ports;

/// <summary>Downloads one picture. A failure is expected often enough that it returns null.</summary>
public interface IImageFetcher
{
    Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken);
}
