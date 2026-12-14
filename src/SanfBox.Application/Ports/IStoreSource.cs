using SanfBox.Domain.Sources;

namespace SanfBox.Application.Ports;

/// <summary>
/// One shop platform. The adapter walks the shop's pagination to the end and returns the whole
/// catalogue: the caller never sees a page.
/// </summary>
public interface IStoreSource
{
    StorePlatform Platform { get; }

    Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken);
}

/// <summary>Asks a shop what it answers on the endpoints that identify its platform.</summary>
public interface IStoreProbe
{
    Task<StoreProbes> ProbeAsync(StoreAddress address, CancellationToken cancellationToken);
}
