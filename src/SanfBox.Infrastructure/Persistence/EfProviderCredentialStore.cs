using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Security;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The credential store on top of the tool's own database. It writes ciphertext and the masked tail;
/// it reads the ciphertext back and decrypts it only for the call that asked, then forgets it.
/// </summary>
public sealed class EfProviderCredentialStore : IProviderCredentialStore
{
    private readonly Func<SanfBoxDbContext> _contexts;
    private readonly CredentialCipher _cipher;
    private readonly TimeProvider _clock;

    public EfProviderCredentialStore(Func<SanfBoxDbContext> contexts, CredentialCipher cipher, TimeProvider clock)
    {
        _contexts = contexts;
        _cipher = cipher;
        _clock = clock;
    }

    public async Task<string?> SecretAsync(string provider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        await using var context = _contexts();
        var row = await context.Credentials
            .AsNoTracking()
            .FirstOrDefaultAsync(credential => credential.Provider == Normalise(provider), cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : _cipher.Decrypt(row.CipherText);
    }

    public async Task SaveAsync(string provider, string secret, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrEmpty(secret);

        await using var context = _contexts();
        var name = Normalise(provider);
        var row = await context.Credentials
            .FirstOrDefaultAsync(credential => credential.Provider == name, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            row = new ProviderCredential { Provider = name, CipherText = string.Empty, MaskedTail = string.Empty };
            context.Credentials.Add(row);
        }

        row.CipherText = _cipher.Encrypt(secret);
        row.MaskedTail = CredentialCipher.Mask(secret);
        row.UpdatedAt = _clock.GetUtcNow();

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ProviderCredentialState>> ListAsync(CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var rows = await context.Credentials
            .AsNoTracking()
            .OrderBy(credential => credential.Provider)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. rows.Select(row => new ProviderCredentialState(row.Provider, row.MaskedTail, row.UpdatedAt, row.SelectedModel))];
    }

    public async Task<string?> SelectedModelAsync(string provider, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        await using var context = _contexts();
        var row = await context.Credentials
            .AsNoTracking()
            .FirstOrDefaultAsync(credential => credential.Provider == Normalise(provider), cancellationToken)
            .ConfigureAwait(false);

        return row?.SelectedModel;
    }

    public async Task SaveSelectedModelAsync(string provider, string model, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(model);

        await using var context = _contexts();
        var name = Normalise(provider);
        var row = await context.Credentials
            .FirstOrDefaultAsync(credential => credential.Provider == name, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            // A model is only ever picked for a provider that already has a key, so a missing row means
            // the key was never saved: there is nothing to attach the choice to.
            return;
        }

        row.SelectedModel = model.Trim();
        row.UpdatedAt = _clock.GetUtcNow();
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Normalise(string provider) => provider.Trim().ToLowerInvariant();
}
