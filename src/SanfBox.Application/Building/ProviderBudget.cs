namespace SanfBox.Application.Building;

/// <summary>The ceilings one installation puts on paid provider calls.</summary>
public sealed record ProviderLimits(int MaxCallsPerDay, int MaxConcurrentCalls)
{
    /// <summary>Finite by default: a limit that is not set is a limit that is not there, and this one costs money.</summary>
    public static ProviderLimits Default { get; } = new(MaxCallsPerDay: 200, MaxConcurrentCalls: 2);

    public ProviderLimits Validated() => this with
    {
        MaxCallsPerDay = Math.Max(1, MaxCallsPerDay),
        MaxConcurrentCalls = Math.Max(1, MaxConcurrentCalls),
    };
}

/// <summary>One paid call that was allowed, as the record keeps it.</summary>
public sealed record ProviderCall(string Provider, DateTimeOffset At, string Outcome)
{
    public string? Model { get; init; }
}

/// <summary>Why a call was refused. The screen says which, because the three are not the same problem.</summary>
public enum ProviderRefusal
{
    None,
    DailyLimit,
    TooManyAtOnce,

    /// <summary>The allowance cannot be established, so nothing paid may run. A ceiling that fails open is not one.</summary>
    AllowanceUnknown,
}

/// <summary>Permission to make one call, or the reason it was refused.</summary>
public sealed record ProviderLease(ProviderRefusal Refusal, string Provider)
{
    public bool Allowed => Refusal == ProviderRefusal.None;

    public string Sentence => Refusal switch
    {
        ProviderRefusal.DailyLimit => "وصلنا للحد اليومي لنداءات المزوّد (" + Provider + "). جرّب بكرة أو اقرا محليًا.",
        ProviderRefusal.TooManyAtOnce => "في نداءات كتير شغالة على المزوّد (" + Provider + ") دلوقتي. استنى شوية وجرّب تاني.",
        ProviderRefusal.AllowanceUnknown => "مش قادرين نتأكد من استهلاك المزوّد (" + Provider + ") دلوقتي، فمش هنستخدمه. القراءة هتتم محليًا.",
        _ => string.Empty,
    };
}

/// <summary>
/// The ceiling on spending, checked before a call rather than after: a daily count per provider and a cap on how many
/// calls may be in flight at once. Both are enforced here rather than in the readers, so a new reader cannot forget
/// them, and the record of what was allowed is kept next to the counters for the same reason.
///
/// It is a singleton on purpose: a budget rebuilt per request would count every request as the first one.
/// </summary>
public sealed class ProviderBudget
{
    private readonly ProviderLimits _limits;
    private readonly TimeProvider _clock;
    private readonly Dictionary<string, int> _callsToday = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _inFlight = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ProviderCall> _record = [];
    private readonly Lock _gate = new();
    private DateOnly _day;

    private readonly IProviderUsageStore? _store;
    private bool _established;

    public ProviderBudget(ProviderLimits limits, TimeProvider clock, IProviderUsageStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(clock);

        _limits = limits.Validated();
        _clock = clock;
        _store = store;
        _day = Today();
    }

    /// <summary>
    /// Reads what was already spent today, so a restart inside the day does not hand out a fresh allowance. Called once
    /// when the host starts; a store that cannot be read leaves the counters empty and the reason is the caller's to log.
    /// </summary>
    public async Task HydrateAsync(CancellationToken cancellationToken)
    {
        if (_store is null)
        {
            // No store means no way to know what was spent before this process: the allowance stays unestablished and
            // paid calls are refused until a host gives this budget somewhere to read from.
            return;
        }

        var counts = await _store.CountsAsync(Today(), cancellationToken).ConfigureAwait(false);

        lock (_gate)
        {
            _day = Today();
            _callsToday.Clear();
            foreach (var pair in counts)
            {
                _callsToday[pair.Key] = pair.Value;
            }

            // Only now is the allowance known. A store that threw leaves this false, and a false here closes the paid
            // path rather than opening it: a ceiling nobody can check is not a ceiling.
            _established = true;
        }
    }

    public ProviderLimits Limits => _limits;

    /// <summary>True once the day's allowance is known. Until then nothing paid may run.</summary>
    public bool Established
    {
        get
        {
            lock (_gate)
            {
                return _established;
            }
        }
    }

    /// <summary>
    /// A budget for a host that has no storage of its own and says so: the counters are per run, and the allowance is
    /// known to be exactly what this run has spent. Only a caller that has accepted that trade may use it.
    /// </summary>
    public static ProviderBudget InMemory(ProviderLimits limits, TimeProvider clock) =>
        new(limits, clock) { _established = true };

    /// <summary>What was allowed, newest last. The plan's cost record, before it is written anywhere durable.</summary>
    public IReadOnlyList<ProviderCall> Record
    {
        get
        {
            lock (_gate)
            {
                return [.. _record];
            }
        }
    }

    /// <summary>Asks permission for one call. A lease that is allowed must be released, whatever the call did.</summary>
    public ProviderLease Begin(string provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        lock (_gate)
        {
            if (!_established)
            {
                return new ProviderLease(ProviderRefusal.AllowanceUnknown, provider);
            }

            RollIfNewDay();

            var used = _callsToday.GetValueOrDefault(provider);
            if (used >= _limits.MaxCallsPerDay)
            {
                return new ProviderLease(ProviderRefusal.DailyLimit, provider);
            }

            var running = _inFlight.GetValueOrDefault(provider);
            if (running >= _limits.MaxConcurrentCalls)
            {
                return new ProviderLease(ProviderRefusal.TooManyAtOnce, provider);
            }

            _callsToday[provider] = used + 1;
            _inFlight[provider] = running + 1;
            return new ProviderLease(ProviderRefusal.None, provider);
        }
    }

    /// <summary>Closes a lease and records what came of the call: answered, refused, or threw.</summary>
    public async Task ReleaseAsync(ProviderLease lease, string outcome, string? model = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lease);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);

        if (!lease.Allowed)
        {
            return;
        }

        ProviderCall call;
        lock (_gate)
        {
            var running = _inFlight.GetValueOrDefault(lease.Provider);
            _inFlight[lease.Provider] = Math.Max(0, running - 1);
            call = new ProviderCall(lease.Provider, _clock.GetUtcNow(), outcome) { Model = model };
            _record.Add(call);
        }

        if (_store is not null)
        {
            // Written where a restart can read it. A store that fails must not make the call look unrecorded in memory
            // only: the exception is the caller's, and the in-memory record already has the call.
            await _store.RecordAsync(call, DateOnly.FromDateTime(call.At.UtcDateTime), cancellationToken).ConfigureAwait(false);
        }
    }

    private void RollIfNewDay()
    {
        var today = Today();
        if (today == _day)
        {
            return;
        }

        _day = today;
        _callsToday.Clear();
    }

    private DateOnly Today() => DateOnly.FromDateTime(_clock.GetUtcNow().UtcDateTime);
}
