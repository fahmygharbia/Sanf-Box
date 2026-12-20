using SanfBox.Application.Suppliers;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Application.Refresh;

/// <summary>
/// Which sources a periodic pass may read, decided in one place. It is a function over directory entries rather than a
/// lookup inside the host, because the rules here are the product's answer to "may this be read at all": a hidden supplier
/// is not read, a denied source is not read, a paused one is a target the pass reports as paused instead of reading, and a
/// source whose handle cannot be parsed is not read either. Those are worth a test each, and a rule that only exists inside
/// a service collection cannot have one.
/// </summary>
public static class RefreshTargetList
{
    /// <summary>How far back a channel is read when a pass reaches it, and how many posts it may take.</summary>
    public const int WindowDays = 30;

    /// <summary>How many posts one channel read may take.</summary>
    public const int WindowPosts = 200;

    public static IReadOnlyList<RefreshTarget> From(IReadOnlyList<DirectoryEntry> entries, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var targets = new List<RefreshTarget>();

        foreach (var entry in entries.Where(entry => entry.Visibility == SupplierVisibility.Visible))
        {
            foreach (var source in entry.Sources.Where(source => source.Kind == SourceKind.TelegramChannel))
            {
                // A denied, revoked or expired source is not read at all, so it is not a target: the pass would only
                // report a decision the directory has already made, or read something nobody is allowed to read.
                var state = source.StateAt(now);
                if (state is SourceStatus.Denied or SourceStatus.Revoked or SourceStatus.Expired)
                {
                    continue;
                }

                if (ChannelHandle.TryCreate(source.Value, out var handle, out _))
                {
                    targets.Add(new RefreshTarget(
                        handle,
                        ChannelPostWindow.LastDays(now, WindowDays, WindowPosts),
                        Paused: state == SourceStatus.Paused));
                }
            }
        }

        return targets;
    }
}
