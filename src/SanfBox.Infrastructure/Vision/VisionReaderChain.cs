using SanfBox.Application.Ports;

namespace SanfBox.Infrastructure.Vision;

/// <summary>
/// The providers, in the order the operator chose, with the disabled ones left out entirely. Two rules matter here and
/// both are the plan's: a disabled provider is never invoked - not as a primary, not as a fallback - and a chain with
/// nothing enabled fails as a chain rather than reaching for something paid. The caller treats that failure like any
/// other and reads the posts locally, which is the "no forced paid fallback" rule.
/// </summary>
public sealed class VisionReaderChain : IProductVisionReader
{
    private readonly IReadOnlyList<IProductVisionReader> _readers;

    public VisionReaderChain(IEnumerable<IProductVisionReader> readers, IEnumerable<string>? order = null, IEnumerable<string>? disabled = null)
    {
        ArgumentNullException.ThrowIfNull(readers);

        var off = new HashSet<string>(disabled ?? [], StringComparer.OrdinalIgnoreCase);
        var enabled = readers.Where(reader => !off.Contains(reader.Name)).ToList();

        var wanted = (order ?? []).Select(name => name.Trim()).Where(name => name.Length > 0).ToList();
        if (wanted.Count > 0)
        {
            // An order that names a provider we do not have, or leaves one out, is answered honestly: the ones named
            // come first in that order, and any the operator did not mention follow in their own order rather than
            // disappearing because nobody typed their name.
            var ordered = new List<IProductVisionReader>(enabled.Count);
            foreach (var name in wanted)
            {
                ordered.AddRange(enabled.Where(reader => string.Equals(reader.Name, name, StringComparison.OrdinalIgnoreCase) && !ordered.Contains(reader)));
            }

            ordered.AddRange(enabled.Where(reader => !ordered.Contains(reader)));
            enabled = ordered;
        }

        _readers = enabled;
    }

    public string Name => _readers.Count == 0 ? "none" : string.Join(" then ", _readers.Select(reader => reader.Name));

    /// <summary>True when nothing is enabled, which the caller reads as "use the local reader".</summary>
    public bool IsEmpty => _readers.Count == 0;

    public async Task<VisionReading> ReadAsync(
        IReadOnlyList<VisionImage> images,
        string? postText,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(images);

        if (_readers.Count == 0)
        {
            return VisionReading.Failed(Name, "no vision provider is enabled; the posts are read locally");
        }

        var failures = new List<string>(_readers.Count);
        var exhausted = true;

        foreach (var reader in _readers)
        {
            var reading = await reader.ReadAsync(images, postText, cancellationToken).ConfigureAwait(false);
            if (reading.Failure is null)
            {
                return reading;
            }

            failures.Add(reader.Name + ": " + reading.Failure);
            exhausted &= reading.QuotaExhausted;
        }

        return VisionReading.Failed(Name, string.Join("; ", failures), exhausted);
    }
}
