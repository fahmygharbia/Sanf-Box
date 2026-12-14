using SanfBox.Application.Ports;
using SanfBox.Domain.Sources;

namespace SanfBox.Application.Sources;

/// <summary>
/// The only place that decides which adapter reads a shop. It asks the shop what it answers, turns the
/// answers into a platform, and hands the whole read to that platform's adapter. Everything upstream
/// sees one call and one catalogue, whichever platform answered.
/// </summary>
public sealed class StoreSourceOrchestrator
{
    private readonly IStoreProbe _probe;
    private readonly IReadOnlyDictionary<StorePlatform, IStoreSource> _sources;

    public StoreSourceOrchestrator(IStoreProbe probe, IEnumerable<IStoreSource> sources)
    {
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentNullException.ThrowIfNull(sources);

        _probe = probe;
        _sources = sources.ToDictionary(source => source.Platform);
    }

    public async Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(address);

        var probes = await _probe.ProbeAsync(address, cancellationToken).ConfigureAwait(false);
        var platform = PlatformSignature.Detect(probes);

        if (!_sources.TryGetValue(platform, out var source))
        {
            throw new StoreSourceException(
                platform,
                $"The shop {address.Host} answered as {platform}, and this build has no reader for it.");
        }

        return await source.ReadAsync(address, cancellationToken).ConfigureAwait(false);
    }
}
