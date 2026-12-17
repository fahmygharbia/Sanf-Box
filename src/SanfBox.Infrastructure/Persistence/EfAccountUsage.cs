using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Settings;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>Usage counts in the product's own database.</summary>
public sealed class EfAccountUsage : IAccountUsageStore
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfAccountUsage(Func<SanfBoxDbContext> contexts) => _contexts = contexts;

    public async Task<bool> TryConsumeAsync(string accountId, string window, int limit, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(window);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        await using var context = _contexts();

        // One statement, conditional on there being room: the increment and the refusal are the same act, so two requests arriving
        // together cannot both read the same count and both decide there is room.
        var taken = await context.AccountUsage
            .Where(row => row.AccountId == accountId && row.Window == window && row.Count < limit)
            .ExecuteUpdateAsync(
                update => update.SetProperty(row => row.Count, row => row.Count + 1),
                cancellationToken)
            .ConfigureAwait(false);

        if (taken == 1)
        {
            return true;
        }

        // No row yet for this window: the first use writes one. A racing insert loses on the key and falls back to the guarded update,
        // which then tells the truth about whether there was room.
        var exists = await context.AccountUsage
            .AnyAsync(row => row.AccountId == accountId && row.Window == window, cancellationToken)
            .ConfigureAwait(false);

        if (exists)
        {
            return false;
        }

        context.AccountUsage.Add(new AccountUsageRow { AccountId = accountId, Window = window, Count = 1 });

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException)
        {
            // Somebody else wrote the first use for this window first. Theirs counts; ours has to go through the guard.
            context.ChangeTracker.Clear();
            var retried = await context.AccountUsage
                .Where(row => row.AccountId == accountId && row.Window == window && row.Count < limit)
                .ExecuteUpdateAsync(
                    update => update.SetProperty(row => row.Count, row => row.Count + 1),
                    cancellationToken)
                .ConfigureAwait(false);

            return retried == 1;
        }
    }

    public async Task<bool> TryAcquireSlotAsync(
        string accountId,
        string window,
        int limit,
        DateTimeOffset now,
        TimeSpan staleAfter,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(window);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        // This is the only method that deletes a usage row, so it is confined to the window that is a held slot. An hour-bucketed export
        // window is never reclaimed: deleting one of those rows would hand back exports nobody should have.
        if (!string.Equals(window, AccountUsageWindow.Build, StringComparison.Ordinal))
        {
            throw new ArgumentException("Slots are reclaimed only in the build window.", nameof(window));
        }

        await using var context = _contexts();

        // A holder that died between taking its slot and settling its build never releases it. Reclaiming by age is the only way that
        // slot comes back without someone editing a row by hand, and the age is far beyond any build this product can run.
        var staleBefore = now - staleAfter;
        await context.AccountUsage
            .Where(row => row.AccountId == accountId && row.Window == window && row.UpdatedAt < staleBefore)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        var taken = await context.AccountUsage
            .Where(row => row.AccountId == accountId && row.Window == window && row.Count < limit)
            .ExecuteUpdateAsync(
                update => update
                    .SetProperty(row => row.Count, row => row.Count + 1)
                    .SetProperty(row => row.UpdatedAt, now),
                cancellationToken)
            .ConfigureAwait(false);

        if (taken == 1)
        {
            return true;
        }

        var exists = await context.AccountUsage
            .AnyAsync(row => row.AccountId == accountId && row.Window == window, cancellationToken)
            .ConfigureAwait(false);

        if (exists)
        {
            return false;
        }

        context.AccountUsage.Add(new AccountUsageRow { AccountId = accountId, Window = window, Count = 1, UpdatedAt = now });

        try
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException)
        {
            context.ChangeTracker.Clear();
            var retried = await context.AccountUsage
                .Where(row => row.AccountId == accountId && row.Window == window && row.Count < limit)
                .ExecuteUpdateAsync(
                    update => update
                        .SetProperty(row => row.Count, row => row.Count + 1)
                        .SetProperty(row => row.UpdatedAt, now),
                    cancellationToken)
                .ConfigureAwait(false);

            return retried == 1;
        }
    }

    public async Task ReleaseAsync(string accountId, string window, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(window);

        await using var context = _contexts();

        // Guarded the same way taking a slot is: a release that drove the count below zero would hand out slots nobody ever took.
        await context.AccountUsage
            .Where(row => row.AccountId == accountId && row.Window == window && row.Count > 0)
            .ExecuteUpdateAsync(
                update => update.SetProperty(row => row.Count, row => row.Count - 1),
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<int> CountAsync(string accountId, string window, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(window);

        await using var context = _contexts();

        return await context.AccountUsage
            .AsNoTracking()
            .Where(row => row.AccountId == accountId && row.Window == window)
            .Select(row => row.Count)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
