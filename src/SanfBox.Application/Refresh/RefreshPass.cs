using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Refresh;

/// <summary>One source and what the pass did about it. <see cref="Reason"/> is filled for everything that was not refreshed,
/// because "nothing happened" and "nothing was due" and "the switch is off" look identical without it.</summary>
public sealed record RefreshSourceReport(string Source, SourceRefresh Decision, string? Reason, DateTimeOffset? RetryAt)
{
    public bool Refreshed => Decision == SourceRefresh.Refresh;
}

/// <summary>The whole pass, per source, and whether the product is allowed to refresh at all.</summary>
public sealed record RefreshReport(bool Enabled, IReadOnlyList<RefreshSourceReport> Sources)
{
    public int Refreshed => Sources.Count(source => source.Refreshed);
}

/// <summary>One channel to consider, and how far back to read it.</summary>
public sealed record RefreshTarget(ChannelHandle Handle, ChannelPostWindow Window);

/// <summary>
/// One pass, shared by everything that runs a refresh: the admin route and the background worker call this, so "what a pass
/// does" is written once. It refuses to do anything at all when the switch is off - not "runs and finds nothing due" but no
/// read, no cache write, no fetch - and it reports every source with the reason it was skipped, because a quiet pass and a
/// broken one look the same otherwise.
/// </summary>
public sealed class RefreshPass
{
    private readonly ChannelRefresh _channel;
    private readonly RefreshOptions _options;
    private readonly TimeProvider _clock;

    internal RefreshPass(ChannelRefresh channel, RefreshOptions options, TimeProvider clock)
    {
        _channel = channel;
        _options = options;
        _clock = clock;
    }

    public async Task<RefreshReport> RunAsync(
        IReadOnlyList<RefreshTarget> targets,
        Func<string, (int Failures, DateTimeOffset? LastFailureAt)> state,
        string account,
        int refreshesToday,
        string scope,
        string version,
        string cacheWindow,
        string config,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(state);

        if (!_options.Enabled)
        {
            // Off means off: every source is reported, none is touched.
            return new RefreshReport(
                Enabled: false,
                [.. targets.Select(target => new RefreshSourceReport(
                    target.Handle.Value,
                    SourceRefresh.Disabled,
                    "القراءة الدورية مقفولة في الإعدادات",
                    null))]);
        }

        var reports = new List<RefreshSourceReport>(targets.Count);

        foreach (var target in targets)
        {
            var results = await _channel
                .RunAsync(target.Handle, target.Window, state, account, refreshesToday, scope, version, cacheWindow, config, cancellationToken)
                .ConfigureAwait(false);

            var (item, result) = results.Single();

            reports.Add(result.Failure is { Length: > 0 }
                ? new RefreshSourceReport(target.Handle.Value, item.Decision, "فشلت القراءة: " + result.Failure, item.RetryAt)
                : new RefreshSourceReport(target.Handle.Value, item.Decision, Say(item.Decision), item.RetryAt));
        }

        return new RefreshReport(Enabled: true, reports);
    }

    /// <summary>What a skipped source's reason reads like on the screen. Null for a source that was refreshed.</summary>
    private static string? Say(SourceRefresh decision) => decision switch
    {
        SourceRefresh.Refresh => null,
        SourceRefresh.NotDue => "اتقرأ قريب، مش مستحق دلوقتي",
        SourceRefresh.WaitingForRetry => "مستني بعد فشل سابق",
        SourceRefresh.Paused => "المصدر موقوف",
        SourceRefresh.OverBudget => "وصلنا لحد النداءات في الدورة أو اليوم",
        SourceRefresh.Disabled => "القراءة الدورية مقفولة في الإعدادات",
        _ => decision.ToString(),
    };
}
