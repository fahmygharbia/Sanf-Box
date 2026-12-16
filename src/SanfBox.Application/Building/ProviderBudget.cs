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
}

/// <summary>Permission to make one call, or the reason it was refused.</summary>
public sealed record ProviderLease(ProviderRefusal Refusal, string Provider)
{
    public bool Allowed => Refusal == ProviderRefusal.None;

    public string Sentence => Refusal switch
    {
        ProviderRefusal.DailyLimit => "وصلنا للحد اليومي لنداءات المزوّد (" + Provider + "). جرّب بكرة أو اقرا محليًا.",
        ProviderRefusal.TooManyAtOnce => "في نداءات كتير شغالة على المزوّد (" + Provider + ") دلوقتي. استنى شوية وجرّب تاني.",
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

    public ProviderBudget(ProviderLimits limits, TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(clock);

        _limits = limits.Validated();
        _clock = clock;
        _day = Today();
    }

    public ProviderLimits Limits => _limits;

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
    public void Release(ProviderLease lease, string outcome, string? model = null)
    {
        ArgumentNullException.ThrowIfNull(lease);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);

        if (!lease.Allowed)
        {
            return;
        }

        lock (_gate)
        {
            var running = _inFlight.GetValueOrDefault(lease.Provider);
            _inFlight[lease.Provider] = Math.Max(0, running - 1);
            _record.Add(new ProviderCall(lease.Provider, _clock.GetUtcNow(), outcome) { Model = model });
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
