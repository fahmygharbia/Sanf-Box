namespace SanfBox.Application.Refresh;

/// <summary>
/// The refresh settings an admin owns, in one object: when a source is due, and how old a stored reading may be before it
/// stops being presented as current. They are kept together because they answer the same question from two sides - how
/// often to look, and how long what was found stays usable - and an admin screen that changed one without the other could
/// leave a source refreshed every hour into a reading that expires in a day.
/// </summary>
public sealed record RefreshSettings(RefreshPolicy Policy, FreshnessPolicy Freshness)
{
    /// <summary>Twelve hours between reads, twenty sources a pass, two hundred a day; a day fresh, a week stale.</summary>
    public static RefreshSettings Default { get; } = new(RefreshPolicy.Default, FreshnessPolicy.Default);

    /// <summary>The same settings from the numbers a screen or a configuration file actually holds.</summary>
    public static RefreshSettings From(
        int minimumAgeMinutes,
        int maxRefreshesPerRun,
        int maxRefreshesPerDay,
        int freshForMinutes,
        int staleForMinutes) =>
        new(
            new RefreshPolicy(TimeSpan.FromMinutes(minimumAgeMinutes), maxRefreshesPerRun, maxRefreshesPerDay),
            new FreshnessPolicy(TimeSpan.FromMinutes(freshForMinutes), TimeSpan.FromMinutes(staleForMinutes)));

    /// <summary>Both halves corrected, so a nonsense setting becomes a workable one rather than a source that never runs.</summary>
    public RefreshSettings Validated() => new(Policy.Validated(), Freshness.Validated());
}
