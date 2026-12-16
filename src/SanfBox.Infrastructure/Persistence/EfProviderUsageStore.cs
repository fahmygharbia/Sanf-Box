using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Building;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The day's counts and the record of allowed calls, in the product's own database. One row per provider per UTC day is
/// incremented with the call record in the same unit of work, so the count and the record cannot disagree after a crash.
/// </summary>
public sealed class EfProviderUsageStore : IProviderUsageStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;

    public EfProviderUsageStore(Func<SanfBoxDbContext> contexts, TimeProvider clock)
    {
        _contexts = contexts;
        _clock = clock;
    }

    public async Task<IReadOnlyDictionary<string, int>> CountsAsync(DateOnly day, CancellationToken cancellationToken)
    {
        var key = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await using var context = _contexts();

        return await context.ProviderUsage
            .Where(row => row.Day == key)
            .ToDictionaryAsync(row => row.Provider, row => row.Calls, StringComparer.OrdinalIgnoreCase, cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task RecordAsync(ProviderCall call, DateOnly day, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(call);

        var key = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await using var context = _contexts();

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var usage = await context.ProviderUsage
            .FirstOrDefaultAsync(row => row.Provider == call.Provider && row.Day == key, cancellationToken)
            .ConfigureAwait(false);

        if (usage is null)
        {
            context.ProviderUsage.Add(new ProviderUsageRow { Provider = call.Provider, Day = key, Calls = 1 });
        }
        else
        {
            usage.Calls++;
        }

        context.ProviderCalls.Add(new ProviderCallRow
        {
            Id = Guid.NewGuid().ToString("N"),
            Provider = call.Provider,
            Day = key,
            At = call.At,
            Outcome = call.Outcome,
            Model = call.Model,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }
}
