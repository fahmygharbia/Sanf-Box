namespace SanfBox.Application.Refresh;

/// <summary>
/// The refresh settings as a configuration file holds them: plain numbers, because a section that failed to bind should be
/// visible as a number that was not set rather than as a TimeSpan nobody can read in the file.
///
/// Every value has a default that matches <see cref="RefreshSettings.Default"/>, and <see cref="ToSettings"/> corrects
/// whatever it is given, so a mistyped or missing key produces workable limits instead of a source that never refreshes.
/// </summary>
public sealed class RefreshOptions
{
    public const string SectionName = "Refresh";

    /// <summary>How long after a read of the same source another read is allowed. Twelve hours by default.</summary>
    public int MinimumAgeMinutes { get; set; } = 12 * 60;

    /// <summary>How many sources one pass may read. Twenty by default.</summary>
    public int MaxRefreshesPerRun { get; set; } = 20;

    /// <summary>How many refreshes one day may spend, across every pass. Two hundred by default.</summary>
    public int MaxRefreshesPerDay { get; set; } = 200;

    /// <summary>How long a reading may be presented as current. A day by default.</summary>
    public int FreshForMinutes { get; set; } = 24 * 60;

    /// <summary>How long a reading may still be shown with its date. A week by default.</summary>
    public int StaleForMinutes { get; set; } = 7 * 24 * 60;

    /// <summary>The settings these numbers mean, with both halves corrected.</summary>
    public RefreshSettings ToSettings() => RefreshSettings
        .From(MinimumAgeMinutes, MaxRefreshesPerRun, MaxRefreshesPerDay, FreshForMinutes, StaleForMinutes)
        .Validated();
}
