namespace SanfBox.Application.Settings;

/// <summary>
/// The finite limits one account works inside: how many sources it may build from, how many rows and pictures an export may carry, how
/// many exports it may make in an hour, and how many builds may run at once.
///
/// Every value has a finite default and a range, and the plan's own instruction is why: a limit that can be set to "unlimited" is not a
/// limit, and a commercial plan written into code is a plan nobody can change. What an admin sets is clamped into the range rather than
/// rejected silently, so a typo becomes the nearest sane number and the screen can say which number is in force.
/// </summary>
public sealed record AccountQuotas(
    int Sources,
    int Rows,
    int Images,
    int ExportsPerHour,
    int ParallelBuilds)
{
    public const int MinSources = 1;
    public const int MaxSources = 5000;
    public const int DefaultSources = 50;

    public const int MinRows = 1;
    public const int MaxRows = 20000;
    public const int DefaultRows = 2000;

    public const int MinImages = 0;
    public const int MaxImages = 5000;
    public const int DefaultImages = 200;

    public const int MinExportsPerHour = 1;
    public const int MaxExportsPerHour = 500;
    public const int DefaultExportsPerHour = 30;

    public const int MinParallelBuilds = 1;
    public const int MaxParallelBuilds = 16;
    public const int DefaultParallelBuilds = 2;

    /// <summary>A fresh install: finite numbers that let one person work and stop a sweep.</summary>
    public static AccountQuotas Default { get; } = new(DefaultSources, DefaultRows, DefaultImages, DefaultExportsPerHour, DefaultParallelBuilds);

    /// <summary>
    /// The quotas a configuration asks for, each clamped into its own range. A value that is absent falls back to the default rather than
    /// to unlimited, and a value outside the range becomes the nearest end of it.
    /// </summary>
    public static AccountQuotas For(int? sources, int? rows, int? images, int? exportsPerHour, int? parallelBuilds) => new(
        Math.Clamp(sources ?? DefaultSources, MinSources, MaxSources),
        Math.Clamp(rows ?? DefaultRows, MinRows, MaxRows),
        Math.Clamp(images ?? DefaultImages, MinImages, MaxImages),
        Math.Clamp(exportsPerHour ?? DefaultExportsPerHour, MinExportsPerHour, MaxExportsPerHour),
        Math.Clamp(parallelBuilds ?? DefaultParallelBuilds, MinParallelBuilds, MaxParallelBuilds));

    /// <summary>Whether these are the defaults, so a screen can say "the deployment's default" rather than inventing a number.</summary>
    public bool AreDefaults => Equals(Default);
}
