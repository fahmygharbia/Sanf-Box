using SanfBox.Application.Refresh;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Api;

/// <summary>
/// Where the periodic pass gets its sources: the supplier directory, one target per channel source. The directory already
/// says which sources may be read - a hidden supplier or a denied source is never a target, and a paused one is a target the
/// pass will report as paused rather than read - so the pause is taken from the source's own status rather than guessed at.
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

            var entries = await directory.ListAsync(visibleOnly: false, cancellationToken).ConfigureAwait(false);
            var targets = new List<RefreshTarget>();

            foreach (var entry in entries.Where(entry => entry.Visibility == SupplierVisibility.Visible))
            {
                foreach (var source in entry.Sources.Where(source => source.Kind == SourceKind.TelegramChannel))
                {
                    // A denied source is not read at all, so it is not a target: the pass would only report a decision the
                    // directory has already made.
                    if (source.Status == SourceStatus.Denied)
                    {
                        continue;
                    }

                    if (ChannelHandle.TryCreate(source.Value, out var handle, out _))
                    {
                        targets.Add(new RefreshTarget(
                            handle,
                            ChannelPostWindow.LastDays(DateTimeOffset.UtcNow, 30, 200),
                            Paused: source.Status == SourceStatus.Paused));
                    }
                }
            }

            return targets;
        };
}
