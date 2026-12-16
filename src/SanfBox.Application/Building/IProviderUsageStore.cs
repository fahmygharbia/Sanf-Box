namespace SanfBox.Application.Building;

/// <summary>
/// Where the day's counts and the record of allowed calls live so a restart does not clear them. The budget asks this
/// store what was already spent today, and writes each allowed call through it.
/// </summary>
public interface IProviderUsageStore
{
    /// <summary>The counts written for this UTC day, by provider.</summary>
    Task<IReadOnlyDictionary<string, int>> CountsAsync(DateOnly day, CancellationToken cancellationToken);

    /// <summary>Records one allowed call and adds it to the day's count for its provider, in one unit of work.</summary>
    Task RecordAsync(ProviderCall call, DateOnly day, CancellationToken cancellationToken);
}
