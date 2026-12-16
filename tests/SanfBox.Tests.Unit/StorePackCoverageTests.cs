using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Application.Sources;
using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A shop read that stopped at a ceiling says so on the pack, the same way a channel read does. The adapter is the only
/// thing that knows why its loop ended; this proves the answer survives into the document a writer prints.
/// </summary>
public sealed class StorePackCoverageTests
{
    private static StoreAddress Address() =>
        StoreAddress.TryCreate("https://getpalma.com", out var address, out _) ? address : throw new InvalidOperationException();

    private sealed class ShopifyProbe : IStoreProbe
    {
        public Task<StoreProbes> ProbeAsync(StoreAddress address, CancellationToken cancellationToken) =>
            Task.FromResult(new StoreProbes { ShopifyProducts = true });
    }

    private sealed class CappedShop : IStoreSource
    {
        public StorePlatform Platform => StorePlatform.Shopify;

        public Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken) =>
            Task.FromResult(new StoreCatalogue
            {
                Address = address,
                Platform = StorePlatform.Shopify,
                Title = "Palma",
                PagesRead = 4,
                Products =
                [
                    new StoreProduct
                    {
                        ExternalId = "1",
                        Url = "https://getpalma.com/p/1",
                        Name = "Product 1",
                        Sku = "S1",
                        Quantity = null,
                        Price = new SanfBox.Domain.Catalogue.Money(120m, "EGP"),
                        ImageUrl = null,
                        Category = null,
                        Availability = null,
                    },
                ],
                Notice = SourceNotice.Capped(SourceStopReason.PageCap, pages: 4, products: 900, pageCap: 4),
            });
    }

    private sealed class NoPictures : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
    }

    private sealed class UnchangedPictures : IPicturePreparer
    {
        public byte[] Prepare(byte[] original) => original;
    }

    [Fact]
    public async Task AShopReadStoppedAtACeilingCarriesItsNoticeIntoTheDocument()
    {
        var handler = new BuildStorePackHandler(
            new StoreSourceOrchestrator(new ShopifyProbe(), [new CappedShop()]),
            new NoPictures(),
            new UnchangedPictures(),
            TimeProvider.System);

        var result = await handler.HandleAsync(new StorePackRequest(Address(), ReadPictures: false), progress: null, TestContext.Current.CancellationToken);

        Assert.NotNull(result.Document.Coverage);
        Assert.Equal(SourceCompleteness.Capped, result.Document.Coverage!.Completeness);
        Assert.Equal(SourceStopReason.PageCap, result.Document.Coverage.StoppedBecause);
        Assert.False(result.Document.Coverage.ClaimsFullHistory);
        Assert.Contains("900", result.Document.Coverage.Sentence!, StringComparison.Ordinal);
    }
}
