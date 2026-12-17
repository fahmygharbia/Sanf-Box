using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Publishing;
using SanfBox.Domain.Publishing;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>Published packages in the product's own database.</summary>
public sealed class EfPublications : IPublicationStore
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfPublications(Func<SanfBoxDbContext> contexts) => _contexts = contexts;

    public async Task SaveAsync(Publication publication, string payloadJson, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(publication);
        ArgumentNullException.ThrowIfNull(payloadJson);

        await using var context = _contexts();

        context.Publications.Add(new PublicationRow
        {
            Token = publication.Token,
            AccountId = publication.AccountId,
            DraftId = publication.DraftId,
            Version = publication.Version,
            PublishedAt = publication.PublishedAt,
            ExpiresAt = publication.ExpiresAt,
            UnpublishedAt = publication.UnpublishedAt,
            CodeHash = publication.CodeHash,
            CodeIssuedAt = publication.CodeIssuedAt,
            PayloadJson = payloadJson,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<(Publication Publication, string PayloadJson)?> FindAsync(string token, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);

        await using var context = _contexts();

        var row = await context.Publications
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.Token == token, cancellationToken)
            .ConfigureAwait(false);

        return row is null
            ? null
            : (new Publication(row.Token, row.AccountId, row.DraftId, row.Version, row.PublishedAt, row.ExpiresAt, row.UnpublishedAt, row.CodeHash, row.CodeIssuedAt), row.PayloadJson);
    }

    public async Task<bool> UnpublishAsync(string token, string accountId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);

        await using var context = _contexts();

        var row = await context.Publications
            .FirstOrDefaultAsync(candidate => candidate.Token == token && candidate.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return false;
        }

        // Withdrawing twice is not an error: the first moment is the one that counts, and a second press does not move it.
        row.UnpublishedAt ??= at;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<bool> ReplaceCodeAsync(string token, string accountId, string codeHash, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(codeHash);

        await using var context = _contexts();

        var row = await context.Publications
            .FirstOrDefaultAsync(candidate => candidate.Token == token && candidate.AccountId == accountId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            return false;
        }

        row.CodeHash = codeHash;
        row.CodeIssuedAt = at;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }
}
