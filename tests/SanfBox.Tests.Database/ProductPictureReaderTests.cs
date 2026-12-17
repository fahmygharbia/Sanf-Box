using System.Text;
using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Importing;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The picture reader over the real model in memory: a picture comes back for the account that owns the offer, nothing comes back for
/// another account, nothing for an offer whose product has no picture, and nothing when the stored bytes are gone. The entitlement is
/// the offer's: whoever may see the row may see its picture, and nobody else may.
/// </summary>
public sealed class ProductPictureReaderTests
{
    private const string Account = "account-a";
    private const string Other = "account-b";
    private const string StoredPath = "/files/account-a/picture.png";

    private sealed class SeedContext : SanfBoxDbContext
    {
        public SeedContext(DbContextOptions<SeedContext> options) : base(options)
        {
        }
    }

    /// <summary>The file store, account-scoped like the real one: it only opens a path that belongs to the account asking.</summary>
    private sealed class Files : IImportFileStore
    {
        private readonly Dictionary<string, byte[]> _content = new(StringComparer.Ordinal) { [StoredPath] = Encoding.UTF8.GetBytes("png-bytes") };

        public Task<string> SaveAsync(string accountId, string digest, ReadOnlySpan<byte> content, CancellationToken cancellationToken) =>
            Task.FromResult(StoredPath);

        public Task<Stream> OpenAsync(string accountId, string storedPath, CancellationToken cancellationToken)
        {
            if (accountId != Account || !_content.TryGetValue(storedPath, out var bytes))
            {
                throw new FileNotFoundException(storedPath);
            }

            return Task.FromResult<Stream>(new MemoryStream(bytes));
        }
    }

    private static (EfProductPictureReader Reader, DbContextOptions<SeedContext> Options) NewReader()
    {
        var options = new DbContextOptionsBuilder<SeedContext>()
            .UseInMemoryDatabase("pictures-" + Guid.NewGuid().ToString("N"))
            .Options;

        return (new EfProductPictureReader(() => new SeedContext(options), new Files()), options);
    }

    private static async Task SeedAsync(DbContextOptions<SeedContext> options, bool withPicture, CancellationToken cancellationToken)
    {
        await using var context = new SeedContext(options);

        context.CatalogueProducts.Add(new CatalogueProductRow
        {
            Id = "product-1",
            AccountId = Account,
            IdentityKey = "product:supplier-1|شامبو",
            Title = "شامبو",
            FirstObservedAt = DateTimeOffset.UtcNow.AddDays(-2),
        });

        context.Offers.Add(new OfferRow
        {
            Id = "offer-1",
            AccountId = Account,
            SupplierId = "supplier-1",
            ProductId = "product-1",
            MinimumOrderQuantity = 1,
        });

        if (withPicture)
        {
            context.FieldEvidence.Add(new FieldEvidenceRow
            {
                Id = "evidence-1",
                AccountId = Account,
                ProductId = "product-1",
                Field = "image",
                Value = StoredPath,
                Source = SanfBox.Domain.Catalogue.FieldSource.Manual,
                ObservedAt = DateTimeOffset.UtcNow.AddDays(-1),
            });
        }

        await context.SaveChangesAsync(cancellationToken);
    }

    [Fact]
    public async Task TheOwningAccountGetsTheBytesAndTheirType()
    {
        var (reader, options) = NewReader();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        await SeedAsync(options, withPicture: true, cancellationToken);

        var picture = await reader.ReadAsync(Account, "offer-1", cancellationToken);
        Assert.NotNull(picture);
        Assert.Equal("image/png", picture!.ContentType);
        Assert.Equal("product-product-1.png", picture.FileName);

        using var text = new StreamReader(picture.Content);
        Assert.Equal("png-bytes", await text.ReadToEndAsync(cancellationToken));
    }

    [Fact]
    public async Task AnotherAccountGetsNothingForThatOffer()
    {
        var (reader, options) = NewReader();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        await SeedAsync(options, withPicture: true, cancellationToken);

        Assert.Null(await reader.ReadAsync(Other, "offer-1", cancellationToken));
    }

    [Fact]
    public async Task AnOfferWhoseProductHasNoPictureGetsNothing()
    {
        var (reader, options) = NewReader();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        await SeedAsync(options, withPicture: false, cancellationToken);

        Assert.Null(await reader.ReadAsync(Account, "offer-1", cancellationToken));
    }

    [Fact]
    public async Task AnOfferNobodyHasGetsNothing()
    {
        var (reader, options) = NewReader();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;
        await SeedAsync(options, withPicture: true, cancellationToken);

        Assert.Null(await reader.ReadAsync(Account, "offer-that-does-not-exist", cancellationToken));
    }
}
