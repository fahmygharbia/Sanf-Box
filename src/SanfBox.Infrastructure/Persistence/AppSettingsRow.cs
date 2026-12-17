namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The admin's settings, one row named "app". A row rather than a file so a restart keeps them, and one row
/// rather than a key-value pile so a typo cannot invent a setting that nothing reads.
/// </summary>
public sealed class AppSettingsRow
{
    public required string Name { get; set; }

    /// <summary>How many products the table shows as a sample. The files still carry every product.</summary>
    public int TableSampleSize { get; set; }

    /// <summary>Whether a search that came back with nothing spends a try.</summary>
    public bool CountEmptySearches { get; set; }

    /// <summary>His explicit choice: no provider at all, the local reader only.</summary>
    public bool LocalOnly { get; set; }

    /// <summary>Switched off means never called, even when its key is present and valid.</summary>
    public bool GeminiEnabled { get; set; } = true;

    /// <summary>Switched off means never called, even when its key is present and valid.</summary>
    public bool CloudflareEnabled { get; set; } = true;

    /// <summary>
    /// His own number for how long a cached pack is served, or null to keep the configured default. Null is a real
    /// answer - "nobody chose" - and it is not the same as a number that happens to equal the default.
    /// </summary>
    public int? SupplierCacheHours { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
