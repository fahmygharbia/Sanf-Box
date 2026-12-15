using System.Collections.Concurrent;
using SanfBox.Application.Accounts;

namespace SanfBox.Api;

/// <summary>
/// The account row the cookie names, kept for a few seconds so that checking a session does not cost a
/// query on every request. A screen polling a build used to re-read that row every second and a half, which
/// is load on top of load; revocation still bites at once because any change to an account empties this.
/// </summary>
public sealed class AccountGateCache
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(5);

    private readonly ConcurrentDictionary<string, (AccountRecord Account, DateTimeOffset Until)> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _clock;

    public AccountGateCache(TimeProvider clock) => _clock = clock;

    /// <summary>The cached row while it is fresh, otherwise one read that is then kept for a few seconds.</summary>
    public async Task<AccountRecord?> ResolveAsync(
        string accountId,
        Func<CancellationToken, Task<AccountRecord?>> read,
        CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        if (_entries.TryGetValue(accountId, out var entry) && entry.Until > now)
        {
            return entry.Account;
        }

        var account = await read(cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            _entries.TryRemove(accountId, out _);
            return null;
        }

        _entries[accountId] = (account, now + Lifetime);
        return account;
    }

    /// <summary>Drops everything. Called after any change to an account, so a revoke takes effect at once.</summary>
    public void Clear() => _entries.Clear();
}
