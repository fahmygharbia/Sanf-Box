using SanfBox.Application.Refresh;

namespace SanfBox.Api;

/// <summary>
/// The periodic refresh, which is off unless somebody switches it on. It calls the same pass the admin route calls, so there
/// is one definition of what a refresh does; with the switch off it does not call anything at all.
/// </summary>
public sealed class RefreshWorker : BackgroundService
{
    private readonly RefreshPass _pass;
    private readonly ReadingCache _reads;
    private readonly TimeProvider _clock;
    private readonly RefreshOptions _options;
    private readonly Func<CancellationToken, Task<IReadOnlyList<RefreshTarget>>> _targets;
    private readonly ILogger<RefreshWorker> _logger;

    public RefreshWorker(
        RefreshPass pass,
        ReadingCache reads,
        TimeProvider clock,
        RefreshOptions options,
        Func<CancellationToken, Task<IReadOnlyList<RefreshTarget>>> targets,
        ILogger<RefreshWorker> logger)
    {
        _pass = pass;
        _reads = reads;
        _clock = clock;
        _options = options;
        _targets = targets;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            // Off is a decision, not a failure: said once, in the log, so nobody wonders why nothing is being refreshed.
            _logger.LogInformation("Periodic refresh is off (Refresh:Enabled is false); no source will be read on a schedule.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, _options.IntervalMinutes)));

        do
        {
            try
            {
                var targets = await _targets(stoppingToken).ConfigureAwait(false);

                // The same entry point the admin route uses: one identity, one day count, one definition of a pass.
                var report = await RefreshRun
                    .NowAsync(_pass, _reads, targets, _clock.GetUtcNow(), stoppingToken)
                    .ConfigureAwait(false);

                _logger.LogInformation(
                    "Periodic refresh: {Refreshed} of {Sources} sources read, {Hits} served from cache, {Failed} failed, "
                        + "{Cleaned} old readings removed in {Elapsed} ms, {Ratio} refreshes per hit.",
                    report.Refreshed,
                    report.Sources.Count,
                    report.Hits,
                    report.Failed,
                    report.Cleaned,
                    (long)report.Elapsed.TotalMilliseconds,
                    Math.Round(report.RefreshToHitRatio, 2));
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception error)
            {
                // A pass that fails must not kill the loop: the next interval tries again, and the failure is in the log.
                _logger.LogError(error, "Periodic refresh failed; the next pass will try again.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }
}
