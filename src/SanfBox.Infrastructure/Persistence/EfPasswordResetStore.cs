using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Accounts;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>Reset tokens on top of the tool's own database.</summary>
public sealed class EfPasswordResetStore : IPasswordResetStore
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfPasswordResetStore(Func<SanfBoxDbContext> contexts) => _contexts = contexts;

    public async Task CreateAsync(string accountId, string tokenHash, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        await using var context = _contexts();
        context.PasswordResetTokens.Add(new PasswordResetToken
        {
            Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture),
            AccountId = accountId,
            TokenHash = tokenHash,
            ExpiresAt = expiresAt,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> ConsumeAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);

        await using var context = _contexts();
        var row = await context.PasswordResetTokens
            .FirstOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken)
            .ConfigureAwait(false);

        if (row is null || row.UsedAt is not null || row.ExpiresAt <= now)
        {
            return null;
        }

        row.UsedAt = now;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return row.AccountId;
    }

    public async Task ClearAsync(string accountId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();
        var rows = await context.PasswordResetTokens
            .Where(token => token.AccountId == accountId && token.UsedAt == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var row in rows)
        {
            row.UsedAt = DateTimeOffset.UtcNow;
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
