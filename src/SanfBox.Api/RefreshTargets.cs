using SanfBox.Application.Refresh;
using SanfBox.Application.Suppliers;

namespace SanfBox.Api;

/// <summary>
/// Where the periodic pass gets its sources: the supplier directory, handed to the rule in RefreshTargetList that decides
/// which of them may be read. This class only holds the lookup, so the rules are testable without a host.
/// </summary>
public static class RefreshTargets
{
    public static Func<CancellationToken, Task<IReadOnlyList<RefreshTarget>>> From(IServiceProvider services) =>
        async cancellationToken =>
        {
            var directory = services.GetService<ISupplierDirectory>();
            if (directory is null)
            {
                return [];
            }

            // Every supplier is asked for, hidden ones included: which of their sources may be read is the rule in
            // RefreshTargetList, tested there, rather than a filter this host applies on its own.
            var entries = await directory.ListAsync(visibleOnly: false, cancellationToken).ConfigureAwait(false);

            return RefreshTargetList.From(entries, DateTimeOffset.UtcNow);
        };
}
