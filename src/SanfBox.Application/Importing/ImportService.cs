using SanfBox.Application.Catalogue;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Importing;

namespace SanfBox.Application.Importing;

/// <summary>What an operator typed for one product. Every value is text, so it goes through the same rules a file does.</summary>
public sealed record ManualProductInput(
    string? Title,
    string? Sku,
    string? Category,
    string? UnitPrice,
    string? CartonPrice,
    string? Currency,
    string? Unit,
    string? UnitsPerCarton,
    string? MinimumOrder,
    string? SupplierId);

/// <summary>What manual entry produced: the product and offer, or the faults that stopped it.</summary>
public sealed record ManualProductResult(
    string? ProductId,
    string? OfferId,
    IReadOnlyList<ImportFault> Faults,
    IReadOnlyList<ImportRowFault> RowFaults)
{
    public bool Created => ProductId is not null;
}

/// <summary>One picture on its way in, with the name it arrived under.</summary>
public sealed record ImportPicture(string FileName, byte[] Bytes);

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

    /// <summary>
    /// A product an operator typed in. The values go through the same mapping and the same row rules a file does, so a
    /// price typed by hand is refused for the same reasons a price in a spreadsheet is. The optional picture is checked
    /// by its own bytes, kept like an import's bytes, and recorded as evidence on the offer with its source and note.
    /// </summary>
    public async Task<ManualProductResult> CreateManualAsync(
        string accountId,
        ManualProductInput input,
        ImportPicture? picture,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentNullException.ThrowIfNull(input);

        var map = ImportMapping.Map(ManualHeaders);
        var row = new[]
        {
            input.Title ?? string.Empty,
            input.Sku ?? string.Empty,
            input.Category ?? string.Empty,
            input.UnitPrice ?? string.Empty,
            input.CartonPrice ?? string.Empty,
            input.Currency ?? string.Empty,
            input.Unit ?? string.Empty,
            input.UnitsPerCarton ?? string.Empty,
            input.MinimumOrder ?? string.Empty,
        };

        var (drafts, rowFaults) = ImportValidator.Read([row], map);
        var faults = new List<ImportFault>(map.Faults);

        if (drafts.Count == 0)
        {
            return new ManualProductResult(null, null, faults, rowFaults);
        }

        if (string.IsNullOrWhiteSpace(input.SupplierId))
        {
            faults.Add(ImportFault.RefusedFile("اختار المورد الأول: العرض من غير مورد مش بيخص حد."));
            return new ManualProductResult(null, null, faults, rowFaults);
        }

        var draft = drafts[0];
        var now = _clock.GetUtcNow();
        var productId = Guid.NewGuid().ToString("N");
        var offerId = Guid.NewGuid().ToString("N");

        var product = new CatalogueProduct(
            productId,
            accountId,
            "manual:" + (draft.Sku ?? draft.Title).ToLowerInvariant(),
            draft.Title,
            titleInferred: false,
            sourceCategory: null,
            approvedCategory: draft.Category,
            [],
            now);

        await _offers.SaveProductAsync(product, cancellationToken).ConfigureAwait(false);
        await _offers.SaveOfferAsync(OfferOf(offerId, accountId, input.SupplierId!, draft, RevisionOf(draft, now, "manual:" + offerId)), cancellationToken).ConfigureAwait(false);

        if (picture is not null && ImportImage.Refuse(picture.Bytes, picture.FileName) is { } refusal)
        {
            // The product exists; the picture did not go in, and the caller is told exactly why.
            faults.Add(refusal);
            return new ManualProductResult(productId, offerId, faults, rowFaults);
        }

        if (picture is not null)
        {
            await AttachPictureAsync(accountId, offerId, productId, picture, cancellationToken).ConfigureAwait(false);
        }

        return new ManualProductResult(productId, offerId, faults, rowFaults);
    }

    /// <summary>
    /// A batch of product pictures. Each picture becomes a product whose name comes from its file name and is marked as
    /// inferred, because a file name is not a supplier's title; each keeps its own bytes and its own evidence. A file
    /// that is not a picture is reported and skipped, and the rest of the batch still goes in.
    /// </summary>
    public async Task<ImportOutcome> CreateFromPicturesAsync(
        string accountId,
        string? supplierId,
        IReadOnlyList<ImportPicture> pictures,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentNullException.ThrowIfNull(pictures);

        var now = _clock.GetUtcNow();
        var rowFaults = new List<ImportRowFault>();
        var drafts = new List<ImportDraft>();
        var created = 0;
        long bytes = 0;
        var digests = new List<string>();

        for (var index = 0; index < pictures.Count; index++)
        {
            var picture = pictures[index];
            var row = index + 1;

            if (ImportImage.Refuse(picture.Bytes, picture.FileName) is { } refusal)
            {
                rowFaults.Add(new ImportRowFault(row, "image", refusal.Code, refusal.Detail));
                continue;
            }

            var draft = new ImportDraft(
                row,
                ImportImage.TitleFromFileName(picture.FileName),
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                1,
                null);

            var productId = Guid.NewGuid().ToString("N");
            var offerId = Guid.NewGuid().ToString("N");

            var product = new CatalogueProduct(
                productId,
                accountId,
                "picture:" + ImportValidator.DigestOf(picture.Bytes)[..32],
                draft.Title,
                titleInferred: true,
                sourceCategory: null,
                approvedCategory: null,
                [],
                now);

            await _offers.SaveProductAsync(product, cancellationToken).ConfigureAwait(false);
            await _offers.SaveOfferAsync(OfferOf(offerId, accountId, supplierId ?? string.Empty, draft, []), cancellationToken).ConfigureAwait(false);
            await AttachPictureAsync(accountId, offerId, productId, picture, cancellationToken).ConfigureAwait(false);

            drafts.Add(draft);
            created++;
            bytes += picture.Bytes.Length;
            digests.Add(ImportValidator.DigestOf(picture.Bytes));
        }

        var digest = ImportValidator.DigestOf(System.Text.Encoding.UTF8.GetBytes(string.Join('|', digests)));

        // A picture batch has no single kept file: each picture is kept under its own digest, so the record carries the
        // digest of the batch and the count, and says so by its kind rather than pointing at a file that does not exist.
        var run = new ImportRun(
            Guid.NewGuid().ToString("N"),
            accountId,
            string.IsNullOrWhiteSpace(supplierId) ? null : supplierId,
            ImportSource.Image,
            "pictures",
            digest,
            bytes,
            "pictures/" + digest,
            pictures.Count,
            rowFaults.Count,
            created,
            ImportRunState.Committed,
            now,
            now);

        await _imports.AddAsync(run, cancellationToken).ConfigureAwait(false);

        var preview = new ImportPreview(digest, ImportSource.Image, "pictures", new ColumnMap([], []), drafts, rowFaults, []);
        return new ImportOutcome(run, preview, false);
    }

    /// <summary>Stores one picture and records it as evidence on the offer, with the source that says a person chose it.</summary>
    private async Task AttachPictureAsync(string accountId, string offerId, string productId, ImportPicture picture, CancellationToken cancellationToken)
    {
        var digest = ImportValidator.DigestOf(picture.Bytes);
        var storedPath = await _files.SaveAsync(accountId, digest, picture.Bytes, cancellationToken).ConfigureAwait(false);

        await _offers.AddEvidenceAsync(
            accountId,
            offerId,
            productId,
            new FieldEvidence(
                "image",
                storedPath,
                FieldSource.Manual,
                excerpt: "صورة رفعها المشغّل بنفسه",
                observedAt: _clock.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }

    private static readonly string[] ManualHeaders =
    [
        "name", "sku", "category", "unit price", "carton price", "currency", "unit", "units per carton", "minimum",
    ];

    private static IReadOnlyList<OfferPriceRevision> RevisionOf(ImportDraft draft, DateTimeOffset now, string reference)
    {
        var tiers = Tiers(draft);
        return tiers.Count == 0 ? [] : [new OfferPriceRevision(Guid.NewGuid().ToString("N"), tiers, now, now, FieldSource.Manual, reference)];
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
