using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Settings;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>The admin's settings, read and written through the one row that holds them.</summary>
public sealed class EfAppSettingsStore : IAppSettingsStore
{
    private const string RowName = "app";

    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _time;

    public EfAppSettingsStore(Func<SanfBoxDbContext> contexts, TimeProvider time)
    {
        _contexts = contexts;
        _time = time;
    }

    public async Task<AppSettings> ReadAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var row = await context.AppSettings.FirstOrDefaultAsync(settings => settings.Name == RowName, cancellationToken).ConfigureAwait(false);

        // No row yet is not an error: it is a fresh install, and the defaults are what it means.
        return row is null
            ? AppSettings.Default
            : new AppSettings(row.TableSampleSize, row.CountEmptySearches, row.LocalOnly, row.GeminiEnabled, row.CloudflareEnabled, row.SupplierCacheHours);
    }

    public async Task<AppSettings> SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var normalised = settings.WithinRange();

        await using var context = _contexts();
        var row = await context.AppSettings.FirstOrDefaultAsync(settings => settings.Name == RowName, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            row = new AppSettingsRow { Name = RowName };
            context.AppSettings.Add(row);
        }

        row.TableSampleSize = normalised.TableSampleSize;
        row.CountEmptySearches = normalised.CountEmptySearches;
        row.LocalOnly = normalised.LocalOnly;
        row.GeminiEnabled = normalised.GeminiEnabled;
        row.CloudflareEnabled = normalised.CloudflareEnabled;
        row.SupplierCacheHours = normalised.SupplierCacheHours;
        row.UpdatedAt = _time.GetUtcNow();
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return normalised;
    }
}
