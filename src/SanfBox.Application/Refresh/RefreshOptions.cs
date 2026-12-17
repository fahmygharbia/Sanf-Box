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

    /// <summary>
    /// Whether the product refreshes sources on its own. Off by default: a crawler that switches itself on at install is a
    /// decision nobody made, and in a pilot it is the wrong one.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// How long a cached reading is kept after its observation before a pass removes it. Thirty days by default: a reading
    /// nobody has used in a month is not a reading the next pass will reach for, and the table should not grow for ever.
    /// </summary>
    public int RetentionDays { get; set; } = 30;

    /// <summary>How often the background worker runs a pass, when it is on. An hour by default.</summary>
    public int IntervalMinutes { get; set; } = 60;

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
