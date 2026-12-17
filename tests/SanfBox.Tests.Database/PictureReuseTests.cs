using Microsoft.EntityFrameworkCore;
using SanfBox.Application.Building;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Importing;
using SanfBox.Application.Ports;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;
using SanfBox.Domain.Suppliers;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The saving this feature exists for, driven through the real build handler, the real picture store and the real directory:
/// a build of a source whose picture address has not changed must make no picture request at all, and a build whose address
/// did change must make exactly one and replace what was kept.
///
/// It runs on the in-memory model rather than a live engine, so it is a model test of the whole path rather than a database
/// test; the live engine's part - that the row round-trips - is the Database job's.
/// </summary>
public sealed class PictureReuseTests
{
    private const string Account = "account-1";
    private const string SupplierId = "supplier-1";

    private sealed class CountingFetcher : IImageFetcher
    {
        public int Calls { get; private set; }

        public Task<byte[]?> FetchAsync(string url, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult<byte[]?>([1, 2, 3, 4]);
        }
    }

    private sealed class OnePostChannel(string pictureUrl) : IChannelSource
    {
        public string Name => "test-channel";

        public string PictureUrl { get; set; } = pictureUrl;

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(handle, "متجر الاختبار", string.Empty, [], null, null)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            ChannelReadState state,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            yield return new ChannelPost(
                handle,
                1001,
                new DateTimeOffset(2026, 12, 17, 1, 0, 0, TimeSpan.Zero),
                "شامبو جوز الهند ٤٠٠ مل\nالسعر 12.50 جنيه",
                [new PostMedia(MediaKind.Photo, PictureUrl, 0)]);
        }
    }

    private sealed class NoImageReading : IProductImageReader
    {
        public Task<ProductImageReading> ReadAsync(byte[] image, string? postText, int? textUnitsPerCarton, CancellationToken cancellationToken) =>
            Task.FromResult(new ProductImageReading());
    }

    private sealed class Files : IImportFileStore
    {
        private readonly Dictionary<string, byte[]> _content = new(StringComparer.Ordinal);
        private int _next;

        public Task<string> SaveAsync(string accountId, string digest, ReadOnlySpan<byte> content, CancellationToken cancellationToken)
        {
            var path = "/files/" + accountId + "/" + (++_next) + ".jpg";
            _content[path] = content.ToArray();
            return Task.FromResult(path);
        }

        public Task<Stream> OpenAsync(string accountId, string storedPath, CancellationToken cancellationToken)
        {
            if (!storedPath.StartsWith("/files/" + accountId + "/", StringComparison.Ordinal) || !_content.TryGetValue(storedPath, out var bytes))
            {
                throw new FileNotFoundException(storedPath);
            }

            return Task.FromResult<Stream>(new MemoryStream(bytes));
        }
    }

    private static async Task<(DbContextOptions<SeedContext> Options, EfProductPictures Pictures, CountingFetcher Fetcher, OnePostChannel Channel)> FixtureAsync(CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<SeedContext>()
            .UseInMemoryDatabase("pictures-reuse-" + Guid.NewGuid().ToString("N"))
            .Options;

        // The directory has to know the source: a picture is only kept for a supplier that exists, because the identity a
        // picture is kept under is supplier plus name.
        Assert.True(ChannelHandle.TryCreate("kidsworldstore", out var handle, out _));
        Assert.True(SourceIdentity.TryChannelKey(handle.Value, out var channelKey, out _));

        await using (var context = new SeedContext(options))
        {
            context.Suppliers.Add(new SanfBox.Infrastructure.Persistence.Supplier
            {
                Id = SupplierId,
                Kind = SupplierKind.TelegramChannel,
                Value = handle.Value,
                Title = "متجر الاختبار",
                CreatedAt = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero),
                CreatedBy = "owner@example.com",
            });
            context.SupplierSources.Add(new SupplierSourceRow
            {
                Id = "source-1",
                SupplierId = SupplierId,
                Kind = SourceKind.TelegramChannel,
                Value = handle.Value,
                IdentityKey = channelKey,
                Status = SourceStatus.Qualified,
            });
            await context.SaveChangesAsync(cancellationToken);
        }

        var pictures = new EfProductPictures(() => new SeedContext(options), new Files(), TimeProvider.System);
        return (options, pictures, new CountingFetcher(), new OnePostChannel("https://cdn.example/p/1.jpg"));
    }

    private static BuildSanfBoxHandler Handler(
        DbContextOptions<SeedContext> options,
        OnePostChannel channel,
        CountingFetcher fetcher,
        IProductPictures pictures) =>
        new(channel, fetcher, new NoImageReading(), TimeProvider.System, vision: null, kept: pictures);

    private static async Task<(BuildPackResult Built, string SourceKey)> BuildOnceAsync(
        DbContextOptions<SeedContext> options,
        OnePostChannel channel,
        CountingFetcher fetcher,
        IProductPictures pictures,
        CancellationToken cancellationToken)
    {
        Assert.True(ChannelHandle.TryCreate("kidsworldstore", out var handle, out _));
        Assert.True(SourceIdentity.TryChannelKey(handle.Value, out var channelKey, out _));

        var built = await Handler(options, channel, fetcher, pictures)
            .HandleAsync(
                new BuildPackRequest(handle, ChannelPostWindow.LastDays(new DateTimeOffset(2026, 12, 17, 1, 0, 0, TimeSpan.Zero), 7), ReadPictures: true) { AccountId = Account },
                progress: null,
                cancellationToken);

        var directory = new EfSupplierDirectory(() => new SeedContext(options), TimeProvider.System);
        await new KeepProductPictures(pictures, directory).RunAsync(Account, built, channelKey, cancellationToken);

        return (built, channelKey);
    }

    [Fact]
    public async Task ASecondBuildOfTheSameAddressMakesNoPictureRequestAtAll()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (options, pictures, fetcher, channel) = await FixtureAsync(cancellationToken);

        var first = await BuildOnceAsync(options, channel, fetcher, pictures, cancellationToken);
        Assert.Single(first.Built.Document.Products);
        Assert.Equal("https://cdn.example/p/1.jpg", first.Built.Document.Products[0].ImageUrl);
        Assert.Single(first.Built.Pictures);
        Assert.Equal(1, fetcher.Calls);

        var identity = ProductIdentity.For(SupplierId, first.Built.Document.Products[0].Name!);
        var keptFirst = await pictures.ReadAsync(Account, identity, cancellationToken);
        Assert.NotNull(keptFirst);

        var second = await BuildOnceAsync(options, channel, fetcher, pictures, cancellationToken);

        // The acceptance test: the second build of an unchanged address does not ask the provider once.
        Assert.Equal(1, fetcher.Calls);
        var keptSecond = await pictures.ReadAsync(Account, identity, cancellationToken);
        Assert.NotNull(keptSecond);
        Assert.Equal("https://cdn.example/p/1.jpg", first.Built.Document.Products[0].ImageUrl);
        Assert.Equal(second.Built.Document.Products[0].ImageUrl, first.Built.Document.Products[0].ImageUrl);
    }

    [Fact]
    public async Task AChangedAddressCostsExactlyOneRequestAndReplacesTheStoredPicture()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (options, pictures, fetcher, channel) = await FixtureAsync(cancellationToken);

        await BuildOnceAsync(options, channel, fetcher, pictures, cancellationToken);
        Assert.Equal(1, fetcher.Calls);

        channel.PictureUrl = "https://cdn.example/p/2.jpg";
        await BuildOnceAsync(options, channel, fetcher, pictures, cancellationToken);

        Assert.Equal(2, fetcher.Calls);

        var identity = ProductIdentity.For(SupplierId, "شامبو جوز الهند 400 مل");
        await using var context = new SeedContext(options);
        var row = await context.ProductPictures.SingleAsync(picture => picture.AccountId == Account && picture.IdentityKey == identity, cancellationToken);
        Assert.Equal("https://cdn.example/p/2.jpg", row.SourceUrl);
    }

    private sealed class SeedContext(DbContextOptions<SeedContext> options) : SanfBoxDbContext(options);
}
