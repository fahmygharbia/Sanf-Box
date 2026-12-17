using System.Text;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Importing;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Importing;
using SanfBox.Infrastructure.Importing;

namespace SanfBox.Tests.Unit;

/// <summary>
/// SP-005's import rules at the service level: the same file twice is one import, a bad row is reported while the good
/// ones still go in, a file of a kind we do not read stores nothing, and another account's import is not found rather
/// than refused. The CSV reader and the mapping rules are the real ones; only the stores are in memory.
/// </summary>
public sealed class ImportServiceTests
{
    private static readonly ImportLimits Limits = ImportLimits.Default;
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 20, 0, 0, TimeSpan.Zero);

    private static (ImportService Service, MemoryImports Imports, MemoryFiles Files, MemoryOffers Offers) Build()
    {
        var imports = new MemoryImports();
        var files = new MemoryFiles();
        var offers = new MemoryOffers();
        var service = new ImportService(imports, files, [new CsvImportReader()], offers, new FixedClock());
        return (service, imports, files, offers);
    }

    private static Stream Csv(string text) => new MemoryStream(Encoding.UTF8.GetBytes(text));

    private static async Task CommitAsync(ImportService service, string supplierId, string csv, CancellationToken cancellationToken)
    {
        var preview = await service.PreviewAsync("account-a", supplierId, "prices.csv", Csv(csv), Limits, cancellationToken);
        await service.CommitAsync("account-a", preview.Run!.Id, Limits, cancellationToken);
    }

    [Fact]
    public async Task ARowWhoseMinimumOrderCellIsBlankRecordsNoReading()
    {
        // Import to freshness, through the real service: the file maps the column, this row leaves it empty. The offer gets
        // the floor of one because a sale is at least one thing, and the reading says nobody stated it.
        var (service, _, _, offers) = Build();
        var csv = "name,price,minimum\nشامبو,40,\n";
        var cancellationToken = TestContext.Current.CancellationToken;

        var preview = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv(csv), Limits, cancellationToken);
        await service.CommitAsync("account-a", preview.Run!.Id, Limits, cancellationToken);

        // The same header with a value in the cell is the companion test, so a blank cell here is a mapped column with an
        // empty cell rather than an unmapped column.
        var offer = Assert.Single(offers.Offers);
        Assert.Equal(1, offer.MinimumOrderQuantity);
        Assert.Equal(FieldSource.None, offer.MinimumOrderSource);

        var minimum = Assert.Single(OfferFieldReadings.Of(offer, Now), reading => reading.Field == "minimumOrder");
        Assert.Null(minimum.ObservedAt);
    }

    [Fact]
    public async Task ARowThatStatesAMinimumOrderRecordsOne()
    {
        var (service, _, _, offers) = Build();
        var csv = "name,price,minimum\nشامبو,40,12\n";
        var cancellationToken = TestContext.Current.CancellationToken;

        var preview = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv(csv), Limits, cancellationToken);
        await service.CommitAsync("account-a", preview.Run!.Id, Limits, cancellationToken);

        var offer = Assert.Single(offers.Offers);
        Assert.Equal(12, offer.MinimumOrderQuantity);
        Assert.Equal(FieldSource.Text, offer.MinimumOrderSource);

        var minimum = Assert.Single(OfferFieldReadings.Of(offer, Now), reading => reading.Field == "minimumOrder");
        Assert.NotNull(minimum.ObservedAt);
    }

    [Fact]
    public async Task TheSameFileTwiceIsOneImportAndTheSecondAnswerSaysSo()
    {
        var (service, imports, files, _) = Build();
        var csv = "name,price\nشامبو,40\n";

        var first = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv(csv), Limits, TestContext.Current.CancellationToken);
        var second = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv(csv), Limits, TestContext.Current.CancellationToken);

        Assert.False(first.AlreadyImported);
        Assert.True(second.AlreadyImported);
        Assert.Equal(first.Run!.Id, second.Run!.Id);
        Assert.Single(imports.Runs);
        Assert.Single(files.Saved);
        Assert.Single(second.Preview.Rows);
    }

    [Fact]
    public async Task ARowWithNoNameIsReportedWhileTheGoodRowsStillGoIn()
    {
        var (service, _, _, offers) = Build();
        var csv = "name,price\n,40\nبلسم,55\n";

        var preview = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv(csv), Limits, TestContext.Current.CancellationToken);
        var fault = Assert.Single(preview.RowFaults);
        Assert.Equal("missing-title", fault.Code);
        Assert.Single(preview.Preview.Rows);

        var committed = await service.CommitAsync("account-a", preview.Run!.Id, Limits, TestContext.Current.CancellationToken);

        Assert.NotNull(committed);
        Assert.Single(offers.Offers);
        Assert.Equal(55m, offers.Offers[0].Prices[0].Tiers[0].Price.Amount);
    }

    [Fact]
    public async Task AnImportedRowLandsUnderAProductKeyedByItsSupplierAndItsName()
    {
        var (service, _, _, offers) = Build();
        var cancellationToken = TestContext.Current.CancellationToken;

        // The same product name from two suppliers: two imports, two products, each carrying its own supplier.
        await CommitAsync(service, "supplier-1", "name,sku,price\nشامبو جوز الهند,SKU-A,40\n", cancellationToken);
        await CommitAsync(service, "supplier-2", "name,sku,price\nشامبو جوز الهند,SKU-B,45\n", cancellationToken);

        Assert.Equal(2, offers.Products.Count);
        Assert.Contains(offers.Products, product => product.IdentityKey == ProductIdentity.For("supplier-1", "شامبو جوز الهند"));
        Assert.Contains(offers.Products, product => product.IdentityKey == ProductIdentity.For("supplier-2", "شامبو جوز الهند"));

        var first = offers.Offers.Single(offer => offer.SupplierId == "supplier-1");
        var second = offers.Offers.Single(offer => offer.SupplierId == "supplier-2");
        Assert.NotEqual(offers.OfferProducts[first.OfferId], offers.OfferProducts[second.OfferId]);

        // A third import of the same name for the same supplier reuses that supplier's product: a second row is a new price,
        // not a second product.
        await CommitAsync(service, "supplier-1", "name,sku,price\nشامبو جوز الهند,SKU-A,50\n", cancellationToken);

        Assert.Equal(2, offers.Products.Count);
        Assert.Equal(2, offers.OfferProducts.Count);
        Assert.Equal(2, offers.Offers.Single(offer => offer.SupplierId == "supplier-1").Prices.Count);
    }

    [Fact]
    public async Task AnImportedRowWithNoNameIsRefusedAndWritesNothing()
    {
        var (service, _, _, offers) = Build();
        var cancellationToken = TestContext.Current.CancellationToken;

        // The refusal belongs where the row is read, before anything is written: a product always has a name.
        var preview = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv("name,sku,price\n   ,SKU-X,40\n"), Limits, cancellationToken);
        var fault = Assert.Single(preview.RowFaults);
        Assert.Equal("missing-title", fault.Code);

        await service.CommitAsync("account-a", preview.Run!.Id, Limits, cancellationToken);

        Assert.Empty(offers.Offers);
        Assert.Empty(offers.Products);
    }

    [Fact]
    public async Task ASecondCommitOfTheSameFileAppendsARevisionAndNeverRewritesTheOffer()
    {
        var (service, _, _, offers) = Build();

        // The SKU is what says two rows are the same offer at the same supplier; without one there is nothing to match
        // on, which is why this test carries one and the evidence file records that limit in plain words.
        var csv = "name,sku,price\nشامبو,SKU-1,40\n";

        var preview = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv(csv), Limits, TestContext.Current.CancellationToken);
        await service.CommitAsync("account-a", preview.Run!.Id, Limits, TestContext.Current.CancellationToken);

        var changed = "name,sku,price\nشامبو,SKU-1,45\n";
        var second = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv(changed), Limits, TestContext.Current.CancellationToken);
        await service.CommitAsync("account-a", second.Run!.Id, Limits, TestContext.Current.CancellationToken);

        var offer = Assert.Single(offers.Offers);
        Assert.Equal(2, offer.Prices.Count);
        Assert.Equal(40m, offer.Prices[0].Tiers[0].Price.Amount);
        Assert.Equal(45m, offer.Prices[1].Tiers[0].Price.Amount);
    }

    [Fact]
    public async Task ReplayingACommitOfTheSameRunWritesNothingAndKeepsTheRevisionCount()
    {
        var (service, _, _, offers) = Build();
        var preview = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv("name,sku,price\nشامبو,SKU-1,40\n"), Limits, TestContext.Current.CancellationToken);

        var first = await service.CommitAsync("account-a", preview.Run!.Id, Limits, TestContext.Current.CancellationToken);
        var replay = await service.CommitAsync("account-a", preview.Run!.Id, Limits, TestContext.Current.CancellationToken);

        Assert.NotNull(first);
        Assert.NotNull(replay);
        Assert.Equal(ImportRunState.Committed, replay!.Run!.State);

        // The replay answers with the record that exists and appends nothing: one offer, one revision, one price.
        var offer = Assert.Single(offers.Offers);
        Assert.Single(offer.Prices);
        Assert.Equal(40m, offer.Prices[0].Tiers[0].Price.Amount);
    }

    [Fact]
    public async Task TheSameFileForTwoSuppliersIsTwoImportsAndEachCommitsToItsOwnSupplier()
    {
        var (service, imports, _, offers) = Build();
        var csv = "name,sku,price\nشامبو,SKU-1,40\n";

        var first = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv(csv), Limits, TestContext.Current.CancellationToken);
        var second = await service.PreviewAsync("account-a", "supplier-2", "prices.csv", Csv(csv), Limits, TestContext.Current.CancellationToken);

        // Two records, because the supplier is part of the identity; neither is "already imported".
        Assert.False(first.AlreadyImported);
        Assert.False(second.AlreadyImported);
        Assert.NotEqual(first.Run!.Id, second.Run!.Id);
        Assert.Equal(2, imports.Runs.Count);

        await service.CommitAsync("account-a", first.Run.Id, Limits, TestContext.Current.CancellationToken);
        await service.CommitAsync("account-a", second.Run!.Id, Limits, TestContext.Current.CancellationToken);

        // Each offer belongs to the supplier its own file was sent for.
        Assert.Equal(2, offers.Offers.Count);
        Assert.Contains(offers.Offers, offer => offer.SupplierId == "supplier-1");
        Assert.Contains(offers.Offers, offer => offer.SupplierId == "supplier-2");
    }

    [Fact]
    public async Task AFileOfAKindWeDoNotReadStoresNothingAndSaysWhy()
    {
        var (service, imports, files, _) = Build();

        var outcome = await service.PreviewAsync("account-a", null, "archive.rar", new MemoryStream([0x52, 0x61, 0x72]), Limits, TestContext.Current.CancellationToken);

        Assert.Null(outcome.Run);
        Assert.Empty(imports.Runs);
        Assert.Empty(files.Saved);
        var fault = Assert.Single(outcome.FileFaults);
        Assert.Equal("refused-file", fault.Code);
    }

    [Fact]
    public async Task AnotherAccountsImportIsNotFoundRatherThanRefused()
    {
        var (service, _, _, _) = Build();
        var preview = await service.PreviewAsync("account-a", "supplier-1", "prices.csv", Csv("name,price\nشامبو,40\n"), Limits, TestContext.Current.CancellationToken);

        var other = await service.CommitAsync("account-b", preview.Run!.Id, Limits, TestContext.Current.CancellationToken);

        Assert.Null(other);
    }

    [Fact]
    public async Task AFileWithNoSupplierIsNotTurnedIntoOffers()
    {
        var (service, _, _, offers) = Build();
        var preview = await service.PreviewAsync("account-a", null, "prices.csv", Csv("name,price\nشامبو,40\n"), Limits, TestContext.Current.CancellationToken);

        var committed = await service.CommitAsync("account-a", preview.Run!.Id, Limits, TestContext.Current.CancellationToken);

        Assert.NotNull(committed);
        Assert.Empty(offers.Offers);
        Assert.Contains(committed!.FileFaults, fault => fault.Code == "refused-file");
    }

    [Fact]
    public async Task AManualProductGoesThroughTheSameRulesAFileDoes()
    {
        var (service, _, _, offers) = Build();

        var created = await service.CreateManualAsync(
            "account-a",
            new ManualProductInput("شامبو", "SKU-9", "عناية", "40", null, "EGP", "قطعة", "12", "6", "supplier-1"),
            picture: null,
            TestContext.Current.CancellationToken);

        Assert.True(created.Created);
        var offer = Assert.Single(offers.Offers);
        Assert.Equal(40m, offer.Prices[0].Tiers[0].Price.Amount);
        Assert.Equal(12, offer.UnitsPerCarton);
        Assert.Equal(6, offer.MinimumOrderQuantity);

        var refused = await service.CreateManualAsync(
            "account-a",
            new ManualProductInput("شامبو", null, null, "حوالي ٤٠", null, "EGP", null, null, null, "supplier-1"),
            picture: null,
            TestContext.Current.CancellationToken);

        Assert.False(refused.Created);
        Assert.Equal("bad-number", Assert.Single(refused.RowFaults).Code);
    }

    [Fact]
    public async Task AManualProductWithNoSupplierIsRefusedBecauseAnOfferBelongsToSomeone()
    {
        var (service, _, _, offers) = Build();

        var result = await service.CreateManualAsync(
            "account-a",
            new ManualProductInput("شامبو", null, null, "40", null, "EGP", null, null, null, null),
            picture: null,
            TestContext.Current.CancellationToken);

        Assert.False(result.Created);
        Assert.Empty(offers.Offers);
        Assert.Contains(result.Faults, fault => fault.Code == "refused-file");
    }

    [Fact]
    public async Task APictureThatIsNotAPictureIsRefusedAndNothingIsWritten()
    {
        var (service, _, _, offers) = Build();

        var result = await service.CreateManualAsync(
            "account-a",
            new ManualProductInput("شامبو", null, null, "40", null, "EGP", null, null, null, "supplier-1"),
            new ImportPicture("photo.jpg", "definitely not a picture"u8.ToArray()),
            TestContext.Current.CancellationToken);

        Assert.False(result.Created);
        Assert.Contains(result.Faults, fault => fault.Code == "refused-file");
        Assert.Empty(offers.Evidence);
        Assert.Empty(offers.Offers);
        Assert.Empty(offers.Batches);
    }

    [Fact]
    public async Task ARealPictureIsKeptAndRecordedAsEvidenceOnTheOffer()
    {
        var (service, _, files, offers) = Build();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];

        var result = await service.CreateManualAsync(
            "account-a",
            new ManualProductInput("شامبو", null, null, "40", null, "EGP", null, null, null, "supplier-1"),
            new ImportPicture("shampoo.png", png),
            TestContext.Current.CancellationToken);

        Assert.True(result.Created);
        Assert.Empty(result.Faults);
        Assert.Single(files.Saved);
        var evidence = Assert.Single(offers.Evidence);
        Assert.Equal("image", evidence.Field);
        Assert.Equal(FieldSource.Manual, evidence.Source);
    }

    [Fact]
    public async Task ABatchOfPicturesBecomesProductsWithInferredTitlesAndTheBadFileIsSkipped()
    {
        var (service, imports, _, offers) = Build();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 4, 5, 6];

        var outcome = await service.CreateFromPicturesAsync(
            "account-a",
            "supplier-1",
            [
                new ImportPicture("شامبو_400-مل.png", png),
                new ImportPicture("بلسم.jpg", jpeg),
                new ImportPicture("ملاحظات.txt", "notes"u8.ToArray()),
            ],
            TestContext.Current.CancellationToken);

        Assert.Equal(2, outcome.Preview.Rows.Count);
        Assert.Equal(2, outcome.Run!.CommittedCount);
        Assert.Equal(ImportRunState.Committed, outcome.Run.State);
        Assert.Equal(ImportSource.Image, outcome.Run.Source);
        Assert.Single(outcome.RowFaults);

        Assert.Equal(2, offers.Offers.Count);
        Assert.Equal(2, offers.Evidence.Count);
        Assert.Single(imports.Runs);
    }

    [Fact]
    public async Task ABatchWithNoSupplierIsRefusedBeforeAnythingIsWritten()
    {
        var (service, imports, _, offers) = Build();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

        var outcome = await service.CreateFromPicturesAsync(
            "account-a",
            supplierId: null,
            [new ImportPicture("شامبو.png", png)],
            TestContext.Current.CancellationToken);

        Assert.Null(outcome.Run);
        Assert.Contains(outcome.FileFaults, fault => fault.Code == "refused-file");
        Assert.Empty(offers.Offers);
        Assert.Empty(offers.Batches);
        Assert.Empty(imports.Runs);
    }

    [Fact]
    public async Task ABatchIsWrittenInOneCallSoAFailureInsideItLeavesNothing()
    {
        var (service, _, _, offers) = Build();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        byte[] jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 4, 5, 6];

        await service.CreateFromPicturesAsync(
            "account-a",
            "supplier-1",
            [new ImportPicture("شامبو.png", png), new ImportPicture("بلسم.jpg", jpeg)],
            TestContext.Current.CancellationToken);

        var batch = Assert.Single(offers.Batches);
        Assert.Equal(2, batch.Count);
        Assert.All(batch, item => Assert.Equal("supplier-1", item.Offer.SupplierId));
    }

    [Fact]
    public async Task ReplayingTheSameBatchAnswersWithTheSameRunAndWritesNothingAgain()
    {
        var (service, imports, _, offers) = Build();
        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];
        var batch = new[] { new ImportPicture("شامبو.png", png) };

        var first = await service.CreateFromPicturesAsync("account-a", "supplier-1", batch, TestContext.Current.CancellationToken);
        var replay = await service.CreateFromPicturesAsync("account-a", "supplier-1", batch, TestContext.Current.CancellationToken);

        Assert.False(first.AlreadyImported);
        Assert.True(replay.AlreadyImported);
        Assert.Equal(first.Run!.Id, replay.Run!.Id);

        // One product, one offer, one write, one record: the replay changed nothing.
        Assert.Single(offers.Batches);
        Assert.Single(offers.Offers);
        Assert.Single(imports.Runs);
    }

    [Fact]
    public async Task TwoAllInvalidBatchesInARowAreBothRefusedAndNeitherCreatesARun()
    {
        var (service, imports, _, offers) = Build();

        var first = await service.CreateFromPicturesAsync(
            "account-a",
            "supplier-1",
            [new ImportPicture("ملاحظات.txt", "notes"u8.ToArray())],
            TestContext.Current.CancellationToken);

        var second = await service.CreateFromPicturesAsync(
            "account-a",
            "supplier-1",
            [new ImportPicture("تقرير.pdf", "%PDF-1.7"u8.ToArray())],
            TestContext.Current.CancellationToken);

        Assert.Null(first.Run);
        Assert.Null(second.Run);
        Assert.Empty(imports.Runs);
        Assert.Empty(offers.Batches);

        // Each refusal carries its own file's reason, not a shared "nothing worked".
        Assert.Contains(first.RowFaults, fault => fault.Detail.Contains("ملاحظات.txt", StringComparison.Ordinal));
        Assert.Contains(second.RowFaults, fault => fault.Detail.Contains("تقرير.pdf", StringComparison.Ordinal));
        Assert.Contains(first.FileFaults, fault => fault.Code == "refused-file");
        Assert.Contains(second.FileFaults, fault => fault.Code == "refused-file");
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MemoryImports : IImportStore
    {
        public List<ImportRun> Runs { get; } = [];

        public Task<ImportRun?> FindByDigestAsync(string accountId, string digest, string? supplierId, CancellationToken cancellationToken) =>
            Task.FromResult(Runs.FirstOrDefault(run =>
                run.AccountId == accountId
                && run.Digest == digest
                && string.Equals(run.SupplierId ?? string.Empty, supplierId ?? string.Empty, StringComparison.Ordinal)));

        public Task<ImportRun?> FindAsync(string accountId, string importId, CancellationToken cancellationToken) =>
            Task.FromResult(Runs.FirstOrDefault(run => run.AccountId == accountId && run.Id == importId));

        public Task<IReadOnlyList<ImportRun>> ListAsync(string accountId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ImportRun>>(Runs.Where(run => run.AccountId == accountId).ToList());

        public Task AddAsync(ImportRun run, CancellationToken cancellationToken)
        {
            Runs.Add(run);
            return Task.CompletedTask;
        }

        public Task MarkCommittedAsync(string accountId, string importId, int committedCount, DateTimeOffset committedAt, CancellationToken cancellationToken)
        {
            var index = Runs.FindIndex(run => run.AccountId == accountId && run.Id == importId);
            Runs[index] = Runs[index] with { State = ImportRunState.Committed, CommittedCount = committedCount, CommittedAt = committedAt };
            return Task.CompletedTask;
        }
    }

    private sealed class MemoryFiles : IImportFileStore
    {
        private readonly Dictionary<string, byte[]> _files = [];

        public List<string> Saved { get; } = [];

        public Task<string> SaveAsync(string accountId, string digest, ReadOnlySpan<byte> content, CancellationToken cancellationToken)
        {
            var path = accountId + "/" + digest + ".bin";
            _files[path] = content.ToArray();
            Saved.Add(path);
            return Task.FromResult(path);
        }

        public Task<Stream> OpenAsync(string accountId, string storedPath, CancellationToken cancellationToken) =>
            Task.FromResult<Stream>(new MemoryStream(_files[storedPath]));
    }

    private sealed class MemoryOffers : IOfferStore
    {
        public List<SupplierOffer> Offers { get; } = [];

        public List<FieldEvidence> Evidence { get; } = [];

        public List<IReadOnlyList<ProductWithOffer>> Batches { get; } = [];

        public Task SaveBatchAsync(string accountId, IReadOnlyList<ProductWithOffer> batch, CancellationToken cancellationToken)
        {
            // Recorded as one call, because that is the point: a batch is written once or not at all.
            Batches.Add(batch);

            foreach (var item in batch)
            {
                Products.Add(item.Product);
                Offers.Add(item.Offer);
                OfferProducts[item.Offer.OfferId] = item.Product.ProductId;
                Evidence.AddRange(item.Evidence);
            }

            return Task.CompletedTask;
        }

        public Task SaveProductAsync(CatalogueProduct product, CancellationToken cancellationToken)
        {
            Products.Add(product);
            return Task.CompletedTask;
        }

        public Task<CatalogueProduct?> FindProductAsync(string accountId, string productId, CancellationToken cancellationToken) =>
            Task.FromResult<CatalogueProduct?>(null);

        public Task<IReadOnlyList<CatalogueProduct>> ListProductsAsync(string accountId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CatalogueProduct>>([.. Products.Where(product => product.AccountId == accountId)]);

        public Task SaveOfferForProductAsync(string accountId, string productId, SanfBox.Domain.Catalogue.SupplierOffer offer, CancellationToken cancellationToken)
        {
            OfferProducts[offer.OfferId] = productId;
            return SaveOfferAsync(offer, cancellationToken);
        }

        /// <summary>Every product written, so a test can say which product an offer landed under.</summary>
        public List<CatalogueProduct> Products { get; } = [];

        /// <summary>Which product each offer was written against.</summary>
        public Dictionary<string, string> OfferProducts { get; } = new(StringComparer.Ordinal);

        public Task SaveOfferAsync(SupplierOffer offer, CancellationToken cancellationToken)
        {
            var index = Offers.FindIndex(existing => existing.OfferId == offer.OfferId);
            if (index < 0)
            {
                Offers.Add(offer);
                return Task.CompletedTask;
            }

            var existing = Offers[index];
            Offers[index] = new SupplierOffer(
                existing.OfferId,
                existing.AccountId,
                existing.SupplierId,
                existing.SourceSku,
                existing.VariantName,
                existing.SaleUnit,
                existing.UnitsPerCarton,
                existing.MinimumOrderQuantity,
                existing.StockState,
                existing.StockQuantity,
                [.. existing.Prices, .. offer.Prices]);
            return Task.CompletedTask;
        }

        public Task<SupplierOffer?> FindOfferAsync(string accountId, string offerId, CancellationToken cancellationToken) =>
            Task.FromResult(Offers.FirstOrDefault(offer => offer.AccountId == accountId && offer.OfferId == offerId));

        public Task<IReadOnlyList<SupplierOffer>> ListOffersAsync(string accountId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SupplierOffer>>(Offers.Where(offer => offer.AccountId == accountId).ToList());

        /// <summary>This fake never answers a search: the results route is driven against the real store.</summary>
        public Task<OfferSearchResult> SearchAsync(string accountId, OfferSearch search, CancellationToken cancellationToken) =>
            throw new NotSupportedException("the results search is driven against the real store");

        public Task<IReadOnlyList<OfferSearchRow>> CompareAsync(string accountId, IReadOnlyList<string> offerIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException("the comparison is driven against the real store");

        public Task<IReadOnlyList<OfferPriceRevision>> RevisionsAsync(string accountId, string offerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OfferPriceRevision>>(Offers.FirstOrDefault(offer => offer.OfferId == offerId)?.Prices ?? []);

        public Task<IReadOnlyList<PriceTier>> TiersAsync(string accountId, string revisionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PriceTier>>([]);

        public Task AddEvidenceAsync(string accountId, string? offerId, string? productId, FieldEvidence evidence, CancellationToken cancellationToken)
        {
            Evidence.Add(evidence);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<FieldEvidence>> EvidenceAsync(string accountId, string? offerId, string? productId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FieldEvidence>>(Evidence);
    }
}
