namespace SanfBox.Application.Refresh;

/// <summary>
/// What a pass runs as. The account is part of the cache key, so it is the identity of the readings and of the failure
/// records: two paths that read the same sources under different accounts would each see an empty cache, count their own
/// day separately, and never learn that the other path already failed on a source. It is one value for directory-sourced
/// refreshes, whatever triggered the read, because there is one supplier directory and one record of what has been read
/// from it.
/// </summary>
public sealed record RefreshIdentity(string Account, string Scope, string Version, string Window, string Config)
{
    /// <summary>The identity every directory-sourced refresh runs under: the on-demand route and the worker alike.</summary>
    public static RefreshIdentity Directory { get; } = new("supplier-directory", "pack", "v1", "30d", "local");
}

/// <summary>
/// The one way to run a pass now. Both the admin route and the background worker come through here, so the identity, the
/// day's count and the call itself are derived once: two call sites building their own arguments is how the route and the
/// worker came to disagree about the account, which made a failure recorded by one invisible to the other.
/// </summary>
public static class RefreshRun
{
    public static async Task<RefreshReport> NowAsync(
        RefreshPass pass,
        ReadingCache reads,
        IReadOnlyList<RefreshTarget> targets,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pass);
        ArgumentNullException.ThrowIfNull(reads);
        ArgumentNullException.ThrowIfNull(targets);

        // The day is UTC, like the clock that reports it: `now.Date` is a DateTime with no offset, and comparing it to a
        // DateTimeOffset reads it as the host's local midnight - so on a host east or west of UTC the day's ceiling would
        // start at a different instant than the one the readings were stamped with.
        var startOfDay = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);

        var refreshesToday = await reads
            .ReadsSinceAsync(startOfDay, cancellationToken)
            .ConfigureAwait(false);

        return await pass
            .RunAsync(targets, RefreshIdentity.Directory, refreshesToday, cancellationToken)
            .ConfigureAwait(false);
    }
}
