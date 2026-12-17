using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using SanfBox.Api;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;
using SanfBox.Infrastructure.Importing;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The upload ceiling at each layer that can refuse. A declared oversize body is refused without being read; an upload
/// that declares nothing stops at the cap while it is streaming; the framework's form limit and the request's body
/// ceiling both carry the same number, so no one layer is the only thing standing between a large upload and memory.
/// </summary>
public sealed class ImportUploadLimitTests
{
    private const long Cap = 1024;

    /// <summary>A stream that counts what was read from it, so "refused without reading" can be checked.</summary>
    private sealed class CountingStream(long length, bool seekable = true) : Stream
    {
        private long _position;

        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => seekable;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position
        {
            get => _position;
            set => _position = value;
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var remaining = length - _position;
            var take = (int)Math.Min(Math.Min(count, remaining), 16);
            if (take <= 0)
            {
                return 0;
            }

            Array.Fill(buffer, (byte)'x', offset, take);
            _position += take;
            BytesRead += take;
            return take;
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task ADeclaredOversizeUploadIsRefusedWithoutReadingAnything()
    {
        var stream = new CountingStream(Cap * 4);

        var bytes = await BoundedRead.ReadAsync(stream, Cap, TestContext.Current.CancellationToken);

        Assert.Null(bytes);
        Assert.Equal(0, stream.BytesRead);
    }

    [Fact]
    public async Task AChunkedUploadWithNoDeclaredLengthStopsAtTheCap()
    {
        var stream = new CountingStream(Cap * 4, seekable: false);

        var bytes = await BoundedRead.ReadAsync(stream, Cap, TestContext.Current.CancellationToken);

        Assert.Null(bytes);
        Assert.True(stream.BytesRead <= Cap + 16, $"read {stream.BytesRead} bytes for a cap of {Cap}");
    }

    [Fact]
    public async Task AnUploadExactlyAtTheCapIsAcceptedAndOneByteMoreIsNot()
    {
        var exact = await BoundedRead.ReadAsync(new CountingStream(Cap, seekable: false), Cap, TestContext.Current.CancellationToken);
        Assert.NotNull(exact);
        Assert.Equal(Cap, exact!.Length);

        var over = await BoundedRead.ReadAsync(new CountingStream(Cap + 1, seekable: false), Cap, TestContext.Current.CancellationToken);
        Assert.Null(over);
    }

    [Fact]
    public async Task TheServiceRefusesAnOversizeUploadAndStoresNothing()
    {
        var imports = new RecordingImports();
        var files = new RecordingFiles();
        var service = new ImportService(imports, files, [new CsvImportReader()], new NoOffers(), TimeProvider.System);

        var outcome = await service.PreviewAsync(
            "account-a",
            "supplier-1",
            "prices.csv",
            new CountingStream(ImportLimits.Default.MaxBytes * 2, seekable: false),
            ImportLimits.Default,
            TestContext.Current.CancellationToken);

        Assert.Null(outcome.Run);
        Assert.Empty(imports.Added);
        Assert.Empty(files.Saved);
        Assert.Equal("refused-file", Assert.Single(outcome.FileFaults).Code);
    }

    [Fact]
    public void ARequestThatDeclaresTooMuchIsAnsweredWithoutReadingItsBody()
    {
        var context = new DefaultHttpContext();
        context.Request.ContentLength = ImportUpload.Cap + 1;
        Assert.True(ImportUpload.DeclaresTooMuch(context.Request));

        context.Request.ContentLength = ImportUpload.Cap;
        Assert.False(ImportUpload.DeclaresTooMuch(context.Request));

        context.Request.ContentLength = null;
        Assert.False(ImportUpload.DeclaresTooMuch(context.Request));
    }

    [Fact]
    public void TheBodyCeilingIsSetOnTheRequestBeforeAnythingIsRead()
    {
        var context = new DefaultHttpContext();
        var feature = new FakeBodySizeFeature();
        context.Features.Set<IHttpMaxRequestBodySizeFeature>(feature);

        ImportUpload.CapBody(context);

        Assert.Equal(ImportUpload.Cap, feature.MaxRequestBodySize);
    }

    [Fact]
    public void TheFormLimitAndTheBodyCeilingAreTheSameNumber()
    {
        var services = new ServiceCollection();
        ImportUpload.Configure(services);
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptions<FormOptions>>().Value;

        Assert.Equal(ImportUpload.Cap, options.MultipartBodyLengthLimit);
        Assert.Equal(ImportUpload.Cap, ImportLimits.Default.MaxBytes);
    }

    private sealed class FakeBodySizeFeature : IHttpMaxRequestBodySizeFeature
    {
        public bool IsReadOnly => false;

        public long? MaxRequestBodySize { get; set; }
    }

    private sealed class RecordingImports : IImportStore
    {
        public List<ImportRun> Added { get; } = [];

        public Task<ImportRun?> FindByDigestAsync(string accountId, string digest, string? supplierId, CancellationToken cancellationToken) => Task.FromResult<ImportRun?>(null);

        public Task<ImportRun?> FindAsync(string accountId, string importId, CancellationToken cancellationToken) => Task.FromResult<ImportRun?>(null);

        public Task<IReadOnlyList<ImportRun>> ListAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ImportRun>>([]);

        public Task AddAsync(ImportRun run, CancellationToken cancellationToken)
        {
            Added.Add(run);
            return Task.CompletedTask;
        }

        public Task MarkCommittedAsync(string accountId, string importId, int committedCount, DateTimeOffset committedAt, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class RecordingFiles : IImportFileStore
    {
        public List<string> Saved { get; } = [];

        public Task<string> SaveAsync(string accountId, string digest, ReadOnlySpan<byte> content, CancellationToken cancellationToken)
        {
            Saved.Add(digest);
            return Task.FromResult(accountId + "/" + digest);
        }

        public Task<Stream> OpenAsync(string accountId, string storedPath, CancellationToken cancellationToken) => throw new InvalidOperationException("nothing was stored");
    }

    private sealed class NoOffers : SanfBox.Application.Catalogue.IOfferStore
    {
        public Task SaveBatchAsync(string accountId, IReadOnlyList<SanfBox.Application.Catalogue.ProductWithOffer> batch, CancellationToken cancellationToken) => throw new InvalidOperationException("nothing should be written");

        public Task SaveProductAsync(SanfBox.Domain.Catalogue.CatalogueProduct product, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<SanfBox.Domain.Catalogue.CatalogueProduct?> FindProductAsync(string accountId, string productId, CancellationToken cancellationToken) => Task.FromResult<SanfBox.Domain.Catalogue.CatalogueProduct?>(null);

        public Task<IReadOnlyList<SanfBox.Domain.Catalogue.CatalogueProduct>> ListProductsAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<SanfBox.Domain.Catalogue.CatalogueProduct>>([]);

        public Task SaveOfferForProductAsync(string accountId, string productId, SanfBox.Domain.Catalogue.SupplierOffer offer, CancellationToken cancellationToken) =>
            SaveOfferAsync(offer, cancellationToken);

        public Task SaveOfferAsync(SanfBox.Domain.Catalogue.SupplierOffer offer, CancellationToken cancellationToken) => throw new InvalidOperationException("nothing should be written");

        public Task<SanfBox.Domain.Catalogue.SupplierOffer?> FindOfferAsync(string accountId, string offerId, CancellationToken cancellationToken) => Task.FromResult<SanfBox.Domain.Catalogue.SupplierOffer?>(null);

        public Task<IReadOnlyList<SanfBox.Domain.Catalogue.SupplierOffer>> ListOffersAsync(string accountId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<SanfBox.Domain.Catalogue.SupplierOffer>>([]);

        /// <summary>This fake never answers a search: the results route is driven against the real store.</summary>
        public Task<OfferSearchResult> SearchAsync(string accountId, OfferSearch search, CancellationToken cancellationToken) =>
            throw new NotSupportedException("the results search is driven against the real store");

        public Task<IReadOnlyList<SanfBox.Application.Catalogue.OfferSearchRow>> CompareAsync(string accountId, IReadOnlyList<string> offerIds, CancellationToken cancellationToken) =>
            throw new NotSupportedException("the comparison is driven against the real store");

        public Task<IReadOnlyList<SanfBox.Domain.Catalogue.OfferPriceRevision>> RevisionsAsync(string accountId, string offerId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<SanfBox.Domain.Catalogue.OfferPriceRevision>>([]);

        public Task<IReadOnlyList<SanfBox.Domain.Catalogue.PriceTier>> TiersAsync(string accountId, string revisionId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<SanfBox.Domain.Catalogue.PriceTier>>([]);

        public Task AddEvidenceAsync(string accountId, string? offerId, string? productId, SanfBox.Domain.Catalogue.FieldEvidence evidence, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<SanfBox.Domain.Catalogue.FieldEvidence>> EvidenceAsync(string accountId, string? offerId, string? productId, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<SanfBox.Domain.Catalogue.FieldEvidence>>([]);
    }
}
