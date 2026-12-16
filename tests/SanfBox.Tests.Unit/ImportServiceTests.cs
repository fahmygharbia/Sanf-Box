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

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class MemoryImports : IImportStore
    {
        public List<ImportRun> Runs { get; } = [];

        public Task<ImportRun?> FindByDigestAsync(string accountId, string digest, CancellationToken cancellationToken) =>
            Task.FromResult(Runs.FirstOrDefault(run => run.AccountId == accountId && run.Digest == digest));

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

        public Task SaveProductAsync(CatalogueProduct product, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<CatalogueProduct?> FindProductAsync(string accountId, string productId, CancellationToken cancellationToken) =>
            Task.FromResult<CatalogueProduct?>(null);

        public Task<IReadOnlyList<CatalogueProduct>> ListProductsAsync(string accountId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<CatalogueProduct>>([]);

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

        public Task<IReadOnlyList<OfferPriceRevision>> RevisionsAsync(string accountId, string offerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OfferPriceRevision>>(Offers.FirstOrDefault(offer => offer.OfferId == offerId)?.Prices ?? []);

        public Task<IReadOnlyList<PriceTier>> TiersAsync(string accountId, string revisionId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PriceTier>>([]);

        public Task AddEvidenceAsync(string accountId, string? offerId, string? productId, FieldEvidence evidence, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<FieldEvidence>> EvidenceAsync(string accountId, string? offerId, string? productId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FieldEvidence>>([]);
    }
}
