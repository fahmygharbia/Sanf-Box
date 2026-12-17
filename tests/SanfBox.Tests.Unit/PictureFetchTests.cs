using SanfBox.Application.Building;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Ports;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The saving this whole piece exists for: a build of a picture the account already keeps must not ask the provider for it.
/// These tests count the fetcher's calls rather than trusting that a code path "should" skip the download - the count is the
/// acceptance test, so it is the thing asserted.
/// </summary>
public sealed class PictureFetchTests
{
    private sealed class CountingFetcher : IImageFetcher
    {
        public int Calls { get; private set; }

        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<byte[]?>([9, 9, 9]);
        }
    }

    private sealed class Kept(params (string Url, byte[] Bytes)[] entries) : IProductPictures
    {
        private readonly Dictionary<string, byte[]> _entries = entries.ToDictionary(entry => entry.Url, entry => entry.Bytes, StringComparer.Ordinal);

        public int Lookups { get; private set; }

        public Task<byte[]?> StoredForUrlAsync(string accountId, string sourceUrl, CancellationToken cancellationToken)
        {
            Lookups++;
            return Task.FromResult(_entries.TryGetValue(sourceUrl, out var bytes) ? bytes : null);
        }

        public Task<bool> KeepAsync(string accountId, string identityKey, string sourceUrl, string contentType, byte[] content, DateTimeOffset observedAt, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("a fetch never writes here");

        public Task<ProductPicture?> ReadAsync(string accountId, string identityKey, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("a fetch never reads a whole picture here");

        public Task<bool> DeleteAsync(string accountId, string identityKey, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("a fetch never deletes");
    }

    [Fact]
    public async Task AKeptPictureIsServedWithNoProviderRequestAtAll()
    {
        var fetcher = new CountingFetcher();
        var kept = new Kept(("https://cdn.example/p/1.jpg", [1, 2, 3]));
        var fetch = new PictureFetch(fetcher, kept, "account-1");

        var bytes = await fetch.GetAsync("https://cdn.example/p/1.jpg", TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 1, 2, 3 }, bytes);
        Assert.Equal(0, fetcher.Calls);
        Assert.Equal(1, fetch.Reused);
        Assert.Equal(0, fetch.Fetched);
    }

    [Fact]
    public async Task APictureTheAccountDoesNotKeepIsFetchedOnce()
    {
        var fetcher = new CountingFetcher();
        var kept = new Kept(("https://cdn.example/p/1.jpg", [1, 2, 3]));
        var fetch = new PictureFetch(fetcher, kept, "account-1");

        var bytes = await fetch.GetAsync("https://cdn.example/p/2.jpg", TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 9, 9, 9 }, bytes);
        Assert.Equal(1, fetcher.Calls);
        Assert.Equal(0, fetch.Reused);
        Assert.Equal(1, fetch.Fetched);
    }

    [Fact]
    public async Task WithoutAnAccountEveryPictureIsFetchedAsBefore()
    {
        // Nothing says who is building, so nothing may be looked up: serving one account's bytes to a build with no account is
        // the one mistake this path must not make.
        var fetcher = new CountingFetcher();
        var kept = new Kept(("https://cdn.example/p/1.jpg", [1, 2, 3]));

        var fetch = new PictureFetch(fetcher, kept, accountId: null);
        var bytes = await fetch.GetAsync("https://cdn.example/p/1.jpg", TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 9, 9, 9 }, bytes);
        Assert.Equal(1, fetcher.Calls);
        Assert.Equal(0, kept.Lookups);
    }

    [Fact]
    public async Task WithoutAStoreEveryPictureIsFetchedAsBefore()
    {
        var fetcher = new CountingFetcher();
        var fetch = new PictureFetch(fetcher, pictures: null, "account-1");

        var bytes = await fetch.GetAsync("https://cdn.example/p/1.jpg", TestContext.Current.CancellationToken);

        Assert.Equal(new byte[] { 9, 9, 9 }, bytes);
        Assert.Equal(1, fetcher.Calls);
    }

    [Fact]
    public async Task AnAddressThatIsNotThereIsRefusedRatherThanFetched()
    {
        var fetch = new PictureFetch(new CountingFetcher(), new Kept(), "account-1");

        await Assert.ThrowsAsync<ArgumentException>(
            () => fetch.GetAsync("  ", TestContext.Current.CancellationToken));
    }
}
