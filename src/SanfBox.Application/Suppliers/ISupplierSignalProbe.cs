using SanfBox.Domain.Channels;

namespace SanfBox.Application.Suppliers;

/// <summary>
/// The cheap change signal: one request that says whether a supplier has published since the cached
/// pull. For a channel it is the newest post id, which costs one preview page and no model. A supplier
/// with no cheap signal returns null, and null means "no cache" rather than "unchanged".
/// </summary>
public interface ISupplierSignalProbe
{
    Task<string?> ForChannelAsync(ChannelHandle handle, CancellationToken cancellationToken);
}
