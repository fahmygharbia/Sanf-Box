using SanfBox.Application.Refresh;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Api;

/// <summary>
/// Where the periodic pass gets its sources: the supplier directory, one target per channel source. A source whose value is
/// not a channel handle is skipped rather than guessed at - a shop URL is read by the store reader, not this one.
/// </summary>
public static class RefreshTargets
{
    public static Func<CancellationToken, Task<IReadOnlyList<RefreshTarget>>> From(IServiceProvider services) =>
        async cancellationToken =>
        {
            var suppliers = services.GetService<ISupplierStore>();
            if (suppliers is null)
            {
                return [];
            }

            var records = await suppliers.ListAsync(null, null, null, cancellationToken).ConfigureAwait(false);
            var targets = new List<RefreshTarget>();

            foreach (var record in records.Where(record => record.Kind == SupplierKind.TelegramChannel))
            {
                if (ChannelHandle.TryCreate(record.Value, out var handle, out _))
                {
                    targets.Add(new RefreshTarget(handle, ChannelPostWindow.LastDays(DateTimeOffset.UtcNow, 30, 200)));
                }
            }

            return targets;
        };
}
