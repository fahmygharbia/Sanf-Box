using SanfBox.Application.Jobs;

namespace SanfBox.Application.Refresh;

/// <summary>
/// What one source's fetch produced, or why it produced nothing, and how long it took. The duration is here because the
/// plan asks for timings and a hit ratio: a pass that reads ten sources in forty seconds and one that takes four minutes
/// look identical in a count, and the difference is what tells an operator whether the schedule fits the day.
/// </summary>
public sealed record RefreshResult(string Source, bool Fetched, string? Payload, string? Failure, TimeSpan Duration = default, int Withdrawn = 0);

/// <summary>
/// Runs one pass: takes the decisions from <see cref="RefreshWork"/>, fetches only what was decided, and writes each
/// reading back through <see cref="ReadingCache"/> so the next pass sees it. The fetch itself is supplied by the caller as a
/// function, which keeps this testable without a network and leaves the choice of reader where it belongs.
///
/// Two rules are enforced here rather than trusted: a source that failed is not fetched again inside its backoff, because the
/// decision already said so; and one source is never fetched twice at once, because two passes overlapping would spend twice
/// on the same read.
/// </summary>
public sealed class RefreshRunner
{
    private readonly ReadingCache _cache;
    private readonly SingleFlight _flight;
    private readonly TimeProvider _clock;

    internal RefreshRunner(ReadingCache cache, SingleFlight flight, TimeProvider clock)
    {
        _cache = cache;
        _flight = flight;
        _clock = clock;
    }

    /// <summary>
    /// Fetches what the plan decided and stores what came back. A fetch that fails is reported rather than thrown: one
    /// broken source must not stop the others in the same pass.
    /// </summary>
    public async Task<IReadOnlyList<RefreshResult>> RunAsync(
        IReadOnlyList<RefreshWorkItem> plan,
        Func<RefreshCandidate, Task<string>> fetch,
        string account,
        string scope,
        string version,
        string window,
        string config,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(fetch);

        var results = new List<RefreshResult>(plan.Count);

        foreach (var item in plan)
        {
            if (!item.ShouldFetch)
            {
                results.Add(new RefreshResult(item.Source, Fetched: false, null, null));
                continue;
            }

            var started = _clock.GetTimestamp();

            try
            {
                // The candidate carries only what the fetch needs; the age and the pause are the plan's business.
                var outcome = await _flight
                    .RunAsync(item.Source, () => fetch(new RefreshCandidate(item.Source, null)))
                    .ConfigureAwait(false);

                if (outcome.Failure is { } failed)
                {
                    // Only the caller that performed the read records the failure; a joiner reports the same answer and
                    // writes nothing, or one broken read would count twice and the backoff would jump.
                    if (outcome.Performed)
                    {
                        await _cache
                            .RecordFailureAsync(item.Source, account, scope, version, window, config, failed.Message, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    results.Add(new RefreshResult(item.Source, Fetched: false, null, failed.Message, _clock.GetElapsedTime(started)));
                    continue;
                }

                var payload = outcome.Value;

                // A caller that joined somebody else's read stores nothing and clears nothing: the caller that performed the
                // read is the one that persists it, so two passes cannot write the same row twice.
                if (!outcome.Performed)
                {
                    results.Add(new RefreshResult(item.Source, Fetched: true, payload, null, _clock.GetElapsedTime(started)));
                    continue;
                }

                // A read that worked clears the record of the ones that did not, so the next plan stops waiting.
                await _cache
                    .ClearFailureAsync(item.Source, account, scope, version, window, config, cancellationToken)
                    .ConfigureAwait(false);

                // What the previous reading held and this one does not, recorded before the new reading replaces it: a post
                // that disappeared from a complete read is the only evidence of a withdrawal this product has, and a partial
                // read establishes nothing.
                var previous = await _cache
                    .ReadAsync(item.Source, account, scope, version, window, config, CacheKind.Observations, cancellationToken)
                    .ConfigureAwait(false);

                var withdrawn = WithdrawnPosts.Between(
                    WithdrawnPosts.FactsOf(previous?.Payload),
                    WithdrawnPosts.FactsOf(payload));

                await _cache
                    .WriteAsync(
                        item.Source,
                        account,
                        scope,
                        version,
                        window,
                        config,
                        payload,
                        _clock.GetUtcNow(),
                        CacheKind.Observations,
                        cancellationToken: cancellationToken)
                    .ConfigureAwait(false);

                // What this records is evidence about the channel - which posts went missing, kept beside the readings it
                // came from - and the count on the pass. It is not what removes a row from a pack: the build decides that,
                // through `WithdrawnRows.Between`, against the pack it is about to replace. Two comparisons, one authority,
                // and this one only reports.
                if (withdrawn.Count > 0)
                {
                    await _cache
                        .WriteAsync(
                            item.Source,
                            account,
                            scope,
                            version,
                            window,
                            config,
                            System.Text.Json.JsonSerializer.Serialize(withdrawn),
                            _clock.GetUtcNow(),
                            CacheKind.Withdrawn,
                            cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                }

                results.Add(new RefreshResult(item.Source, Fetched: true, payload, null, _clock.GetElapsedTime(started), withdrawn.Count));
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                // The failure is recorded where it happened, by the caller that performed the read: a caller that joined an
                // in-flight read reports the failure but does not record it again, or one failure would count twice.
                await _cache
                    .RecordFailureAsync(item.Source, account, scope, version, window, config, error.Message, cancellationToken)
                    .ConfigureAwait(false);

                // The reason travels with the source: the next pass needs it for the backoff, and a person needs to see it.
                results.Add(new RefreshResult(item.Source, Fetched: false, null, error.Message, _clock.GetElapsedTime(started)));
            }
        }

        return results;
    }
}
