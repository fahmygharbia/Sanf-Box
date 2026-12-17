using SanfBox.Application.Catalogue;
using SanfBox.Application.Ports;
using SanfBox.Application.Sources;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Sources;

namespace SanfBox.Tests.Sources;

/// <summary>
/// The store path is the writer for field freshness: what a read established is recorded with the moment it was observed, and
/// what it did not is recorded as checked with no observation. Without a writer the table is a port nothing fills, which is
/// what it was before this test existed.
/// </summary>
public sealed class OfferFieldRecordingTests
{
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);
    }

    private sealed class Recorder : IOfferFieldFreshness
    {
        public List<OfferFieldFreshness> Recorded { get; } = [];

        public Task<IReadOnlyList<OfferFieldFreshness>> ReadAsync(string offerId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<OfferFieldFreshness>>([.. Recorded.Where(state => state.OfferId == offerId)]);

        public Task RecordAsync(OfferFieldFreshness state, CancellationToken cancellationToken)
        {
            Recorded.Add(state);
            return Task.CompletedTask;
        }
    }

    private sealed class Catalogue : IStoreSource
    {
        public StorePlatform Platform => StorePlatform.Custom;

        public Task<StoreCatalogue> ReadAsync(StoreAddress address, CancellationToken cancellationToken) =>
            Task.FromResult(new StoreCatalogue
            {
                Address = address,
                Platform = StorePlatform.Custom,
                Title = "متجر",
                PagesRead = 1,
                Products =
                [
                    new StoreProduct
                    {
                        ExternalId = "offer-with-price",
                        Url = "https://shop.example/products/a",
                        Name = "منتج",
                        Price = new Money(40m, "USD"),
                        Availability = "متوفر",
                    },
                    new StoreProduct
                    {
                        ExternalId = "offer-without-price",
                        Url = "https://shop.example/products/b",
                        Name = "منتج تاني",
                    },
                ],
            });
    }

    private sealed class NoPictures : IPicturePreparer
    {
        public byte[] Prepare(byte[] original) => original;
    }

    private sealed class Probe : IStoreProbe
    {
        public Task<StoreProbes> ProbeAsync(StoreAddress address, CancellationToken cancellationToken) =>
            Task.FromResult(new StoreProbes());
    }

    private sealed class NoImages : IImageFetcher
    {
        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken) => Task.FromResult<byte[]?>(null);
    }

    [Fact]
    public async Task AStoreReadRecordsWhatItEstablishedAndWhatItDidNot()
    {
        var recorder = new Recorder();
        var clock = new Clock();
        var orchestrator = new StoreSourceOrchestrator(new Probe(), [new Catalogue()]);
        var handler = new SanfBox.Application.Building.BuildStorePackHandler(
            orchestrator,
            new NoImages(),
            new NoPictures(),
            clock,
            recorder);

        Assert.True(
            StoreAddress.TryCreate("https://shop.example", out var address, out _),
            "the address has to parse for this test to mean anything");

        await handler.HandleAsync(new SanfBox.Application.Building.StorePackRequest(address, ReadPictures: false), null, TestContext.Current.CancellationToken);

        // Two fields per product, and the price one carries an observation only where the read established a price.
        Assert.Equal(4, recorder.Recorded.Count);
        Assert.All(recorder.Recorded, state => Assert.Equal(clock.GetUtcNow(), state.LastCheckedAt));

        var priced = recorder.Recorded.Single(state => state.OfferId == "offer-with-price" && state.Field == "price");
        Assert.Equal(clock.GetUtcNow(), priced.ObservedAt);

        var unpriced = recorder.Recorded.Single(state => state.OfferId == "offer-without-price" && state.Field == "price");
        Assert.Null(unpriced.ObservedAt);
    }
}
