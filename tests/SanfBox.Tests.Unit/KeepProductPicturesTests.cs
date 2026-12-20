using SanfBox.Application.Building;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Suppliers;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Suppliers;

namespace SanfBox.Tests.Unit;

/// <summary>
/// What a build leaves behind for the next one. These tests are about the rules a kept picture obeys: it belongs to the product
/// its reading named, a product with no name has no identity to keep it under, a picture the build never downloaded is not
/// invented, and a source the directory does not know keeps nothing at all.
/// </summary>
public sealed class KeepProductPicturesTests
{
    private const string Account = "account-1";
    private const string SupplierId = "supplier-1";
    private const string SourceKey = "channel:@kidsworldstore";

    private sealed class RecordingStore : IProductPictures
    {
        public List<(string Identity, string Url, string Type, int Length)> Kept { get; } = [];

        public Task<byte[]?> StoredForUrlAsync(string accountId, string sourceUrl, CancellationToken cancellationToken) =>
            Task.FromResult<byte[]?>(null);

        public Task<bool> KeepAsync(string accountId, string identityKey, string sourceUrl, string contentType, byte[] content, DateTimeOffset observedAt, CancellationToken cancellationToken)
        {
            Kept.Add((identityKey, sourceUrl, contentType, content.Length));
            return Task.FromResult(true);
        }

        public Task<ProductPicture?> ReadAsync(string accountId, string identityKey, CancellationToken cancellationToken) =>
            Task.FromResult<ProductPicture?>(null);

        public Task<bool> DeleteAsync(string accountId, string identityKey, CancellationToken cancellationToken) =>
            Task.FromResult(false);
    }

    private sealed class Directory(string? supplierId) : ISupplierDirectory
    {
        public Task<IReadOnlyList<DirectoryEntry>> ListAsync(bool visibleOnly, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<DirectoryEntry>>([]);

        public Task<DirectoryEntry?> FindAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult<DirectoryEntry?>(null);

        /// <summary>
        /// Nothing here is hidden: the picture keeper asks whether a supplier may be read, which the entry's visibility
        /// answers, and this question is the catalogue's.
        /// </summary>
        public Task<bool> IsHiddenAsync(string id, CancellationToken cancellationToken) => Task.FromResult(false);

        public Task<DirectoryEntry?> FindBySourceAsync(string identityKey, CancellationToken cancellationToken) =>
            Task.FromResult(supplierId is null
                ? null
                : new DirectoryEntry(supplierId, "متجر عالم الأطفال", SupplierVisibility.Visible, [], [], null, null));

        public Task<SupplierSource?> AddSourceAsync(string supplierId, SourceKind kind, string value, SourceStatus status, DateTimeOffset? expiresAt, string? proposedBy, string? actor, string? reason, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<SourceChange> SetSourceStatusAsync(string supplierId, string identityKey, SourceStatus status, DateTimeOffset? expiresAt, bool reauthorising, string? actor, string? reason, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<bool> SetVisibilityAsync(string supplierId, SupplierVisibility visibility, string? actor, string? reason, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<SupplierAudit>> AuditAsync(string supplierId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SupplierAudit>>([]);
    }

    private static BuildPackResult Build(params (string? Name, string? ImageUrl)[] rows)
    {
        Assert.True(ChannelHandle.TryCreate("kidsworldstore", out var handle, out _));
        var post = new ChannelPost(handle, 6547, new DateTimeOffset(2026, 12, 17, 1, 0, 0, TimeSpan.Zero), "نص", []);
        var products = rows
            .Select((row, index) => new ProductEntry
            {
                Position = index + 1,
                Post = post,
                Name = row.Name,
                ImageUrl = row.ImageUrl,
                Status = DataStatus.Text,
            })
            .ToList();

        var document = new SanfBoxDocument(
            new SupplierIdentity(handle, "متجر عالم الأطفال", string.Empty, [], null, null),
            products,
            new PackStats { Products = products.Count },
            ChannelPostWindow.LastDays(post.PublishedAt, 20),
            post.PublishedAt,
            "EGP");

        var pictures = rows
            .Where(row => row.ImageUrl is not null)
            .ToDictionary(row => row.ImageUrl!, _ => new byte[] { 1, 2, 3 }, StringComparer.Ordinal);

        return new BuildPackResult(document, pictures);
    }

    [Fact]
    public async Task EachNamedProductKeepsItsPictureUnderItsOwnIdentity()
    {
        var store = new RecordingStore();
        var keep = new KeepProductPictures(store, new Directory(SupplierId));

        var kept = await keep.RunAsync(Account, Build(("شامبو", "https://cdn.example/p/1.jpg"), ("بلسم", "https://cdn.example/p/2.png")), SourceKey, TestContext.Current.CancellationToken);

        Assert.Equal(2, kept);
        Assert.Contains(store.Kept, row => row.Identity == ProductIdentity.For(SupplierId, "شامبو") && row.Url == "https://cdn.example/p/1.jpg" && row.Type == "image/jpeg");
        Assert.Contains(store.Kept, row => row.Identity == ProductIdentity.For(SupplierId, "بلسم") && row.Type == "image/png");
    }

    [Fact]
    public async Task AProductWithNoNameKeepsNothingBecauseItHasNoIdentity()
    {
        var store = new RecordingStore();
        var keep = new KeepProductPictures(store, new Directory(SupplierId));

        var kept = await keep.RunAsync(Account, Build((null, "https://cdn.example/p/1.jpg")), SourceKey, TestContext.Current.CancellationToken);

        Assert.Equal(0, kept);
        Assert.Empty(store.Kept);
    }

    [Fact]
    public async Task APictureTheBuildNeverDownloadedIsNotInvented()
    {
        var store = new RecordingStore();
        var keep = new KeepProductPictures(store, new Directory(SupplierId));

        // The product names a picture address, but the build's picture map holds nothing for it - a download that failed.
        var built = Build(("شامبو", "https://cdn.example/p/1.jpg")) with { Pictures = new Dictionary<string, byte[]>(StringComparer.Ordinal) };
        var kept = await keep.RunAsync(Account, built, SourceKey, TestContext.Current.CancellationToken);

        Assert.Equal(0, kept);
        Assert.Empty(store.Kept);
    }

    [Fact]
    public async Task ASourceTheDirectoryDoesNotKnowKeepsNothing()
    {
        var store = new RecordingStore();
        var keep = new KeepProductPictures(store, new Directory(supplierId: null));

        var kept = await keep.RunAsync(Account, Build(("شامبو", "https://cdn.example/p/1.jpg")), SourceKey, TestContext.Current.CancellationToken);

        Assert.Equal(0, kept);
        Assert.Empty(store.Kept);
    }

    [Fact]
    public async Task TheAddressDecidesWhatTheBytesAre()
    {
        Assert.Equal("image/png", KeepProductPictures.ContentTypeOf("https://cdn.example/p/1.PNG"));
        Assert.Equal("image/jpeg", KeepProductPictures.ContentTypeOf("https://cdn.example/p/1.jpeg?v=2"));
        Assert.Equal("image/webp", KeepProductPictures.ContentTypeOf("https://cdn.example/p/1.webp"));
        Assert.Equal("application/octet-stream", KeepProductPictures.ContentTypeOf("https://cdn.example/p/1"));
    }
}
