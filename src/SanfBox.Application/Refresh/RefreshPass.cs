using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Application.Refresh;

/// <summary>One source and what the pass did about it. <see cref="Reason"/> is filled for everything that was not stored,
/// because "nothing happened" and "nothing was due" and "the switch is off" look identical without it.</summary>
public sealed record RefreshSourceReport(
    string Source,
    SourceRefresh Decision,
    string? Reason,
    DateTimeOffset? RetryAt,
    bool Stored,
    TimeSpan Duration = default,

    // What the channel lost since the previous reading. Evidence about the source, not an instruction to a pack: the build
    // decides what a pack leaves out, through WithdrawnRows.
    int Withdrawn = 0)
{
    public bool Refreshed => Stored;

    /// <summary>
    /// A source the pass did not read because the cache already had it, inside its minimum age. It is the other half of
    /// the ratio the plan asks to be logged: hits are reads that were not paid for, and a pass that never hits is reading
    /// the same sources over and over.
    /// </summary>
    public bool Hit => Decision == SourceRefresh.NotDue;
}

/// <summary>
/// The whole pass: per source, whether the product is allowed to refresh at all, what was stored, what failed, and how many
/// old readings the same pass removed. <see cref="Refreshed"/> counts only readings that came back and were stored - a failed
/// fetch is a failure, not a refresh.
/// </summary>
public sealed record RefreshReport(
    bool Enabled,
    IReadOnlyList<RefreshSourceReport> Sources,
    int Cleaned = 0)
{
    public int Refreshed => Sources.Count(source => source.Stored);

    /// <summary>Sources the cache already answered, so nothing was read.</summary>
    public int Hits => Sources.Count(source => source.Hit);

    /// <summary>
    /// Refreshes per hit: how much of a pass was paid for against how much the cache answered. Zero when nothing was
    /// refreshed, which is a real answer (a pass of pure hits), so it is not treated as an error.
    /// </summary>
    public double RefreshToHitRatio => Hits == 0 ? Refreshed : (double)Refreshed / Hits;

    /// <summary>How long the reads in this pass took, added up.</summary>
    public TimeSpan Elapsed => Sources.Aggregate(TimeSpan.Zero, (total, source) => total + source.Duration);

    public int Failed => Sources.Count(source => source.Reason is { Length: > 0 } && !source.Stored && source.Decision == SourceRefresh.Refresh);
}

/// <summary>
/// One source to consider, how far back to read it, and what the directory knows about it: whether somebody paused it, and how
/// it has been failing. Those two facts belong on the target because the pass cannot invent them - without them the backoff
/// and the pause can never be reached in production.
/// </summary>
public sealed record RefreshTarget(
    ChannelHandle Handle,
    ChannelPostWindow Window,
    bool Paused = false,
    int Failures = 0,
    DateTimeOffset? LastFailureAt = null);

/// <summary>
/// One pass, shared by everything that runs a refresh: the admin route and the background worker call this, so "what a pass
/// does" is written once.
///
/// The whole set is planned before anything is fetched, so the per-run ceiling, the daily count, the backoff and the pause
/// are decided against the real numbers rather than one target at a time - planning each target on its own would reset the
/// run's allowance every time and make all three of those states unreachable. With the switch off nothing is read and
/// nothing is deleted.
/// </summary>
public sealed class RefreshPass
{
    private readonly RefreshWork _work;
    private readonly RefreshRunner _runner;
    private readonly ChannelReading _reading;
    private readonly ReadingCache _cache;
    private readonly RefreshOptions _options;
    private readonly TimeProvider _clock;

    internal RefreshPass(
        RefreshWork work,
        RefreshRunner runner,
        ChannelReading reading,
        ReadingCache cache,
        RefreshOptions options,
        TimeProvider clock)
    {
        _work = work;
        _runner = runner;
        _reading = reading;
        _cache = cache;
        _options = options;
        _clock = clock;
    }

    public async Task<RefreshReport> RunAsync(
        IReadOnlyList<RefreshTarget> targets,
        RefreshIdentity identity,
        int refreshesToday,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(identity);

        var account = identity.Account;
        var scope = identity.Scope;
        var version = identity.Version;
        var cacheWindow = identity.Window;
        var config = identity.Config;

        if (!_options.Enabled)
        {
            // Off means off: every source is reported, none is touched, nothing is deleted.
            return new RefreshReport(
                Enabled: false,
                [.. targets.Select(target => new RefreshSourceReport(
                    target.Handle.Value,
                    SourceRefresh.Disabled,
                    "القراءة الدورية مقفولة في الإعدادات",
                    null,
                    Stored: false))]);
        }

        var bySource = targets.ToDictionary(target => target.Handle.Value, StringComparer.Ordinal);

        // How a source has been failing is recorded by the runner, under the same identity this pass uses, so it is read
        // back here rather than asked of the caller: a target that arrives without failure state is still planned with the
        // backoff it earned. A target that carries its own numbers is taken at its word, which is what lets a test state
        // the case outright.
        var failures = new Dictionary<string, (int Failures, DateTimeOffset? At)>(StringComparer.Ordinal);
        foreach (var target in targets)
        {
            if (target.Failures > 0 || target.LastFailureAt is not null)
            {
                failures[target.Handle.Value] = (target.Failures, target.LastFailureAt);
                continue;
            }

            var recorded = await _cache
                .ReadFailureAsync(target.Handle.Value, account, scope, version, cacheWindow, config, cancellationToken)
                .ConfigureAwait(false);

            failures[target.Handle.Value] = (recorded?.ConsecutiveFailures ?? 0, recorded?.ConsecutiveFailures > 0 ? recorded.LastFailureAt : null);
        }

        // One plan for the whole set: the run's allowance accumulates across the targets, and each target carries its own
        // pause and failure state, so Paused, WaitingForRetry and OverBudget are decisions this pass can actually reach.
        var plan = await _work
            .PlanAsync(
                [.. targets.Select(target => new RefreshCandidate(target.Handle.Value, null, target.Paused))],
                source => failures[source],
                account,
                refreshesToday,
                scope,
                version,
                cacheWindow,
                config,
                cancellationToken)
            .ConfigureAwait(false);

        var fetched = await _runner
            .RunAsync(
                plan,
                candidate => _reading.ReadAsync(bySource[candidate.Source].Handle, bySource[candidate.Source].Window, cancellationToken),
                account,
                scope,
                version,
                cacheWindow,
                config,
                cancellationToken)
            .ConfigureAwait(false);

        var reports = plan.Zip(fetched, (item, result) => result.Failure is { Length: > 0 }
                ? new RefreshSourceReport(item.Source, item.Decision, "فشلت القراءة: " + result.Failure, item.RetryAt, Stored: false, result.Duration, result.Withdrawn)
                : new RefreshSourceReport(item.Source, item.Decision, Say(item.Decision), item.RetryAt, result.Fetched, result.Duration, result.Withdrawn))
            .ToList();

        // Cleanup rides along with the pass rather than being a separate chore somebody has to remember.
        var cleaned = await _cache
            .CleanupAsync(TimeSpan.FromDays(Math.Max(1, _options.RetentionDays)), cancellationToken)
            .ConfigureAwait(false);

        return new RefreshReport(Enabled: true, reports, cleaned);
    }

    /// <summary>What a source's reason reads like on the screen. Null for a source that was stored.</summary>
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
