using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;

namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// The import records on the tool's own database. Every read starts from the account asking, so a run id on its own
/// reaches nothing: one account cannot read another account's file, its rows or the bytes it was made from.
/// </summary>
public sealed class EfImportStore : IImportStore
{
    private readonly Func<SanfBoxDbContext> _contexts;

    public EfImportStore(Func<SanfBoxDbContext> contexts) => _contexts = contexts;

    public async Task<ImportRun?> FindByDigestAsync(string accountId, string digest, string? supplierId, CancellationToken cancellationToken)
    {
        var scope = supplierId ?? string.Empty;

        await using var context = _contexts();
        var row = await context.ImportRuns
            .AsNoTracking()
            .FirstOrDefaultAsync(
                candidate => candidate.AccountId == accountId && candidate.Digest == digest && candidate.SupplierScope == scope,
                cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToRun(row);
    }

    public async Task<ImportRun?> FindAsync(string accountId, string importId, CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var row = await context.ImportRuns
            .AsNoTracking()
            .FirstOrDefaultAsync(candidate => candidate.AccountId == accountId && candidate.Id == importId, cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : ToRun(row);
    }

    public async Task<IReadOnlyList<ImportRun>> ListAsync(string accountId, CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var rows = await context.ImportRuns
            .AsNoTracking()
            .Where(candidate => candidate.AccountId == accountId)
            .OrderByDescending(candidate => candidate.CreatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.Select(ToRun).ToList();
    }

    public async Task AddAsync(ImportRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);

        await using var context = _contexts();
        context.ImportRuns.Add(new ImportRunRow
        {
            Id = run.Id,
            AccountId = run.AccountId,
            SupplierId = run.SupplierId,
            SupplierScope = run.SupplierId ?? string.Empty,
            Source = run.Source,
            FileName = run.FileName,
            Digest = run.Digest,
            ByteSize = run.ByteSize,
            StoredPath = run.StoredPath,
            RowCount = run.RowCount,
            FaultCount = run.FaultCount,
            CommittedCount = run.CommittedCount,
            State = run.State,
            CreatedAt = run.CreatedAt,
            CommittedAt = run.CommittedAt,
        });

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task MarkCommittedAsync(string accountId, string importId, int committedCount, DateTimeOffset committedAt, CancellationToken cancellationToken)
    {
        await using var context = _contexts();
        var row = await context.ImportRuns
            .FirstOrDefaultAsync(candidate => candidate.AccountId == accountId && candidate.Id == importId, cancellationToken)
            .ConfigureAwait(false);

        if (row is null)
        {
            throw new InvalidOperationException("this import belongs to another account");
        }

        row.State = ImportRunState.Committed;
        row.CommittedCount = committedCount;
        row.CommittedAt = committedAt;
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static ImportRun ToRun(ImportRunRow row) => new(
        row.Id,
        row.AccountId,
        row.SupplierId,
        row.Source,
        row.FileName,
        row.Digest,
        row.ByteSize,
        row.StoredPath,
        row.RowCount,
        row.FaultCount,
        row.CommittedCount,
        row.State,
        row.CreatedAt,
        row.CommittedAt);
}
