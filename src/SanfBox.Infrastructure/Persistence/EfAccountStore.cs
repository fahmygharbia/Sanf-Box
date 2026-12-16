using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Accounts;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>The account store on top of the tool's own database.</summary>
public sealed class EfAccountStore : IAccountStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly TimeProvider _clock;

    public EfAccountStore(Func<SanfBoxDbContext> contexts, TimeProvider clock)
    {
        _contexts = contexts;
        _clock = clock;
    }

    public async Task<AccountRecord?> FindAsync(string email, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        await using var context = _contexts();
        var row = await context.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(account => account.Email == Normalise(email), cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToRecord(row);
    }

    public async Task<AccountRecord?> FindByIdAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Accounts
            .AsNoTracking()
            .FirstOrDefaultAsync(account => account.Id == id, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToRecord(row);
    }

    public async Task SetAllowanceAsync(string id, int allowance, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return;
        }

        row.Allowance = Math.Max(0, allowance);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<AccountRecord> CreateAsync(string email, string passwordHash, AccountRole role, int allowance, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);

        // An empty hash is a real state, not a mistake: an account an admin allowed has no password until that
        // person signs in for the first time and sets one. Refusing empty here made POST /api/accounts answer 400
        // for every account, which is how the CI database run found it. Null is still refused.
        ArgumentNullException.ThrowIfNull(passwordHash);

        await using var context = _contexts();
        var row = new Account
        {
            Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            Email = Normalise(email),
            PasswordHash = passwordHash,
            Role = role,
            Allowance = allowance,
            Used = 0,
            IsActive = true,
            CreatedAt = _clock.GetUtcNow(),
        };

        context.Accounts.Add(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ToRecord(row);
    }

    public async Task SetPasswordAsync(string id, string passwordHash, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return;
        }

        row.PasswordHash = passwordHash;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task SetRoleAsync(string id, AccountRole role, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);
        if (row is null || row.Role == AccountRole.Owner)
        {
            // The owner is never demoted, whatever asked for it.
            return;
        }

        row.Role = role;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AccountRecord>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var rows = await context.Accounts
            .AsNoTracking()
            // The owner is the anchor of the list and stays on top; everyone else is newest first,
            // because an email just allowed is the one the admin is looking for.
            .OrderByDescending(account => account.Role == AccountRole.Owner)
            .ThenByDescending(account => account.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(ToRecord)];
    }

    public async Task<bool> SetActiveAsync(string id, bool active, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);
        if (row is null || row.Role == AccountRole.Owner)
        {
            // The owner is never stopped, whatever asked for it.
            return false;
        }

        row.IsActive = active;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> DeleteAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);
        if (row is null || row.Role == AccountRole.Owner)
        {
            return false;
        }

        context.Accounts.Remove(row);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task CountBuildAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return;
        }

        row.Used++;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task MarkSignedInAsync(string id, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);

        await using var context = _contexts();
        var row = await context.Accounts.FirstOrDefaultAsync(account => account.Id == id, cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return;
        }

        row.LastSignInAt = _clock.GetUtcNow();
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static AccountRecord ToRecord(Account row) =>
        new(row.Id, row.Email, row.Role, row.PasswordHash, row.Allowance, row.Used, row.IsActive, row.CreatedAt, row.LastSignInAt);

    private static string Normalise(string email) => email.Trim().ToLowerInvariant();
}
