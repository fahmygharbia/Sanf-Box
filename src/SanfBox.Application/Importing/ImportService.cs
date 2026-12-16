using SanfBox.Application.Catalogue;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Importing;

namespace SanfBox.Application.Importing;

/// <summary>What a preview or a commit answered: the record, the reading, and whether this file had been here before.</summary>
public sealed record ImportOutcome(ImportRun? Run, ImportPreview Preview, bool AlreadyImported)
{
    /// <summary>Everything wrong with the file, at file level and at row level, in one list for the screen.</summary>
    public IReadOnlyList<ImportFault> FileFaults => Preview.Faults;

    public IReadOnlyList<ImportRowFault> RowFaults => Preview.RowFaults;
}

/// <summary>
/// Reading an uploaded file, keeping it, and writing its rows into the catalogue. The rules that matter here: the
/// digest decides whether this is the same file again, the bytes that are committed are the bytes that were previewed,
/// and a row that failed validation is reported instead of being written.
/// </summary>
public sealed class ImportService
{
    private readonly IImportStore _imports;
    private readonly IImportFileStore _files;
    private readonly IReadOnlyDictionary<ImportSource, IImportSheetReader> _readers;
    private readonly IOfferStore _offers;
    private readonly TimeProvider _clock;

    public ImportService(
        IImportStore imports,
        IImportFileStore files,
        IEnumerable<IImportSheetReader> readers,
        IOfferStore offers,
        TimeProvider clock)
    {
        _imports = imports;
        _files = files;
        _readers = readers.ToDictionary(reader => reader.Source);
        _offers = offers;
        _clock = clock;
    }

    /// <summary>
    /// Reads a file and keeps it. The same bytes uploaded twice answer with the record that already exists, so a
    /// repeated upload cannot become a second import or a second set of rows.
    /// </summary>
    public async Task<ImportOutcome> PreviewAsync(
        string accountId,
        string? supplierId,
        string fileName,
        Stream content,
        ImportLimits limits,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentNullException.ThrowIfNull(content);

        // The cap is enforced while reading, so an upload that declares nothing still cannot allocate past it.
        var bytes = await BoundedRead.ReadAsync(content, limits.MaxBytes, cancellationToken).ConfigureAwait(false);
        if (bytes is null)
        {
            var refusal = ImportFault.RefusedFile($"الملف أكبر من الحد المسموح ({limits.MaxBytes / (1024 * 1024)} ميجابايت).");
            return new ImportOutcome(null, Refused(ImportSource.Csv, fileName, string.Empty, refusal), false);
        }

        var head = bytes.AsSpan(0, Math.Min(bytes.Length, 8));
        if (!ImportFileKind.TryDetect(fileName, head, out var source, out var kindRefusal))
        {
            return new ImportOutcome(null, Refused(ImportSource.Csv, fileName, string.Empty, kindRefusal!), false);
        }

        var digest = ImportValidator.DigestOf(bytes);

        if (await _imports.FindByDigestAsync(accountId, digest, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            // The same file again: the reading is repeated from the bytes that were kept, so the answer is the same
            // answer rather than a claim about it.
            var again = await ReadStoredAsync(accountId, existing, limits, cancellationToken).ConfigureAwait(false);
            return new ImportOutcome(existing, again, true);
        }

        var storedPath = await _files.SaveAsync(accountId, digest, bytes, cancellationToken).ConfigureAwait(false);
        var preview = await ReadAsync(bytes, source, fileName, limits, digest, cancellationToken).ConfigureAwait(false);

        var run = new ImportRun(
            Guid.NewGuid().ToString("N"),
            accountId,
            string.IsNullOrWhiteSpace(supplierId) ? null : supplierId,
            source,
            fileName,
            digest,
            bytes.Length,
            storedPath,
            preview.Rows.Count,
            preview.RowFaults.Count + preview.Faults.Count,
            0,
            ImportRunState.Previewed,
            _clock.GetUtcNow(),
            null);

        await _imports.AddAsync(run, cancellationToken).ConfigureAwait(false);
        return new ImportOutcome(run, preview, false);
    }

    /// <summary>
    /// Writes the rows that passed validation into the catalogue, reading the file that was kept. A row that failed is
    /// not written, and the count written is kept with the record.
    /// </summary>
    public async Task<ImportOutcome?> CommitAsync(string accountId, string importId, ImportLimits limits, CancellationToken cancellationToken)
    {
        var run = await _imports.FindAsync(accountId, importId, cancellationToken).ConfigureAwait(false);
        if (run is null)
        {
            return null;
        }

        // Committing a run that is already committed writes nothing: replaying a commit must not append the same price
        // as a fresh revision. The answer is the record as it stands, read back rather than rebuilt from memory.
        if (run.State == ImportRunState.Committed)
        {
            var settled = await ReadStoredAsync(accountId, run, limits, cancellationToken).ConfigureAwait(false);
            return new ImportOutcome(run, settled, false);
        }

        var preview = await ReadStoredAsync(accountId, run, limits, cancellationToken).ConfigureAwait(false);

        if (run.SupplierId is not { Length: > 0 } supplierId)
        {
            // A file with no supplier cannot become offers: an offer without a supplier is not a fact about anybody.
            return new ImportOutcome(run, preview with { Faults = [.. preview.Faults, ImportFault.RefusedFile("الملف مش مربوط بمورد، فمش هنحوّله لعروض.")] }, false);
        }

        var existing = await _offers.ListOffersAsync(accountId, cancellationToken).ConfigureAwait(false);
        var written = 0;

        foreach (var draft in preview.Rows)
        {
            var match = existing.FirstOrDefault(offer =>
                string.Equals(offer.SupplierId, supplierId, StringComparison.Ordinal)
                && !string.IsNullOrWhiteSpace(draft.Sku)
                && string.Equals(offer.SourceSku, draft.Sku, StringComparison.OrdinalIgnoreCase));

            var tiers = Tiers(draft);
            if (tiers.Count == 0)
            {
                // Nothing to price: the row becomes an offer with no revision rather than a made-up price of zero.
                if (match is null)
                {
                    await _offers.SaveOfferAsync(OfferOf(Guid.NewGuid().ToString("N"), accountId, supplierId, draft, []), cancellationToken).ConfigureAwait(false);
                    written++;
                }

                continue;
            }

            var revision = new OfferPriceRevision(
                Guid.NewGuid().ToString("N"),
                tiers,
                _clock.GetUtcNow(),
                _clock.GetUtcNow(),
                FieldSource.Text,
                "import:" + run.Id);

            if (match is null)
            {
                await _offers.SaveOfferAsync(OfferOf(Guid.NewGuid().ToString("N"), accountId, supplierId, draft, [revision]), cancellationToken).ConfigureAwait(false);
                written++;
                continue;
            }

            // An offer that already exists keeps its history: this import appends a revision and never rewrites one.
            await _offers.SaveOfferAsync(OfferOf(match.OfferId, accountId, supplierId, draft, [revision]), cancellationToken).ConfigureAwait(false);
            written++;
        }

        await _imports.MarkCommittedAsync(accountId, run.Id, written, _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return new ImportOutcome(run with { State = ImportRunState.Committed, CommittedCount = written }, preview, false);
    }

    private static SupplierOffer OfferOf(string offerId, string accountId, string supplierId, ImportDraft draft, IReadOnlyList<OfferPriceRevision> revisions) =>
        new(
            offerId,
            accountId,
            supplierId,
            draft.Sku,
            null,
            draft.Unit,
            draft.UnitsPerCarton,
            draft.MinimumOrder,
            StockState.Unknown,
            null,
            revisions);

    private static IReadOnlyList<PriceTier> Tiers(ImportDraft draft)
    {
        var tiers = new List<PriceTier>();
        if (draft.UnitPrice is { } unit)
        {
            tiers.Add(new PriceTier(PriceKind.Unit, new Money(unit, draft.Currency)));
        }

        if (draft.CartonPrice is { } carton)
        {
            tiers.Add(new PriceTier(PriceKind.Carton, new Money(carton, draft.Currency)));
        }

        return tiers;
    }

    private async Task<ImportPreview> ReadStoredAsync(string accountId, ImportRun run, ImportLimits limits, CancellationToken cancellationToken)
    {
        await using var stream = await _files.OpenAsync(accountId, run.StoredPath, cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        return await ReadAsync(buffer.ToArray(), run.Source, run.FileName, limits, run.Digest, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ImportPreview> ReadAsync(byte[] bytes, ImportSource source, string fileName, ImportLimits limits, string digest, CancellationToken cancellationToken)
    {
        if (!_readers.TryGetValue(source, out var reader))
        {
            return Refused(source, fileName, digest, ImportFault.RefusedFile("مفيش قارئ للنوع ده من الملفات."));
        }

        var sheet = await reader.ReadAsync(new MemoryStream(bytes), fileName, limits, cancellationToken).ConfigureAwait(false);
        if (sheet.Headers.Count == 0)
        {
            return new ImportPreview(digest, source, fileName, new ColumnMap([], []), [], [], sheet.Faults);
        }

        var map = ImportMapping.Map(sheet.Headers);
        var (rows, rowFaults) = ImportValidator.Read(sheet.Rows, map);

        return new ImportPreview(digest, source, fileName, map, rows, rowFaults, [.. sheet.Faults, .. map.Faults]);
    }

    private static ImportPreview Refused(ImportSource source, string fileName, string digest, ImportFault refusal) =>
        new(digest, source, fileName, new ColumnMap([], []), [], [], [refusal]);
}
