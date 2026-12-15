namespace SanfBox.Application.Settings;

/// <summary>
/// What an admin can change while the tool is running. Kept in the database, not in a file, because these
/// are decisions about how the tool behaves and a restart must not undo them.
/// </summary>
public sealed record AppSettings(
    int TableSampleSize,
    bool CountEmptySearches,
    bool LocalOnly = false,
    bool GeminiEnabled = true,
    bool CloudflareEnabled = true)
{
    public const int MinSampleSize = 1;
    public const int MaxSampleSize = 500;
    public const int DefaultSampleSize = 20;

    /// <summary>A fresh install: a sample of twenty rows on the table, and an empty search costs nothing.</summary>
    public static AppSettings Default { get; } = new(DefaultSampleSize, CountEmptySearches: false);

    /// <summary>Whether an admin left this provider switched on. A switched-off provider is never called.</summary>
    public bool ProviderEnabled(string provider) => provider.ToLowerInvariant() switch
    {
        "gemini" => GeminiEnabled,
        "cloudflare" => CloudflareEnabled,
        _ => false,
    };

    /// <summary>The same settings inside the range the screen and the API both enforce.</summary>
    public AppSettings WithinRange() =>
        this with { TableSampleSize = Math.Clamp(TableSampleSize, MinSampleSize, MaxSampleSize) };
}

/// <summary>Where those settings live. One row, read on every build and on every screen that needs them.</summary>
public interface IAppSettingsStore
{
    Task<AppSettings> ReadAsync(CancellationToken cancellationToken);

    Task<AppSettings> SaveAsync(AppSettings settings, CancellationToken cancellationToken);
}
