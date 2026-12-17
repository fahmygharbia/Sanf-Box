using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Api;
using SanfBox.Application.Building;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The manifest route over HTTP, against a pack this process really built: every file listed with its own checksum, the checksum equal
/// to the bytes the download serves, a stranger refused, and another account's pack id answered as if it did not exist.
/// </summary>
[Collection("live-database")]
public sealed class PackManifestRouteTests : IAsyncLifetime
{
    private const string OwnerEmail = "owner@example.com";
    private const string OwnerPassword = "owner-password-1";

    private WebApplicationFactory<Program>? _factory;
    private string _connection = string.Empty;
    private HttpClient _owner = null!;

    public async ValueTask InitializeAsync()
    {
        _connection = LiveDatabase.SqlServer();
        var cancellationToken = TestContext.Current.CancellationToken;

        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        await using (var context = new SqlServerSanfBoxDbContext(options))
        {
            await context.Database.EnsureDeletedAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
        }

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:SanfBox", _connection);
            builder.UseSetting("Security:MasterKey", Convert.ToBase64String(new byte[32]));
            builder.UseSetting("Accounts:OwnerEmail", OwnerEmail);
            builder.UseSetting("Database:AutoMigrate", "false");
        });

        _owner = _factory.CreateClient();
        _owner.DefaultRequestHeaders.Add("X-Sanf-Client", "web");

        var signedIn = await _owner.PostAsJsonAsync("/api/auth/sign-in", new { email = OwnerEmail, password = OwnerPassword }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        _factory?.Dispose();

        if (!string.IsNullOrWhiteSpace(_connection))
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
            await using var context = new SqlServerSanfBoxDbContext(options);
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    /// <summary>A pack this process built, so the manifest describes bytes that exist rather than a stub.</summary>
    private string Build(string accountId)
    {
        var now = new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2));
        var handle = ChannelHandle.ForWebsite("sample-supplier.example");
        var supplier = new SupplierIdentity(handle, "مورد تجريبي للعرض", "مورد للعرض", [], null, null);
        var products = new List<ProductEntry>
        {
            new()
            {
                Position = 1,
                Post = new ChannelPost(handle, 1, now.AddDays(-1), "شاي", []),
                Name = "شاي كشري ٢٥٠ جرام",
                Sku = "TEA-250",
                Quantity = 40,
                UnitPrice = new Money(48m, "EGP"),
                CartonPrice = new Money(576m, "EGP"),
                UnitsPerCarton = 12,
                NameSource = FieldSource.Text,
                UnitsPerCartonSource = FieldSource.Text,
            },
        };

        var document = new SanfBoxDocument(
            supplier,
            products,
            new PackStats { PostsRead = 1, PostsWithText = 1, Products = 1 },
            ChannelPostWindow.LastDays(now, 7),
            now,
            "EGP");

        var store = _factory!.Services.GetRequiredService<PackStore>();
        return store.Save(new BuildPackResult(document, new Dictionary<string, byte[]>()), accountId);
    }

    /// <summary>The account id the owner's session carries, learned from a draft rather than assumed: a test that guesses it would pass
    /// by answering 404 for the wrong reason.</summary>
    private async Task<string> OwnerAccountAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var draft = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf" } }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);

        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        await using var context = new SqlServerSanfBoxDbContext(options);
        return await context.PackageDrafts.AsNoTracking().Select(row => row.AccountId).FirstAsync(cancellationToken);
    }

    [Fact]
    public async Task TheManifestListsEveryFileWithTheChecksumOfTheBytesTheDownloadServes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = Build(await OwnerAccountAsync());

        var answer = await _owner.GetAsync($"/api/packs/{id}/manifest", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        var manifest = await answer.Content.ReadFromJsonAsync<ManifestAnswer>(cancellationToken);
        Assert.Equal(id, manifest!.PackId);
        Assert.Equal(3, manifest.Files.Count);
        Assert.Equal(["docx", "pdf", "xlsx"], manifest.Files.Select(file => file.Format).ToArray());

        // The checksum has to be the file's own: compared against the bytes the download route serves, not against a second hash the
        // manifest computed itself.
        foreach (var file in manifest.Files)
        {
            var download = await _owner.GetAsync($"/api/packs/{id}/pack.{file.Format}", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            var bytes = await download.Content.ReadAsByteArrayAsync(cancellationToken);
            Assert.Equal(bytes.Length, file.Bytes);
            Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), file.Sha256);
        }

        // A built pack carries no version, and the manifest says so rather than inventing one.
        Assert.Null(manifest.Version);
    }

    [Fact]
    public async Task TheArchiveCarriesTheManifestInsideItBesideTheFilesItNames()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = Build(await OwnerAccountAsync());

        var answer = await _owner.GetAsync($"/api/packs/{id}/pack.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal("application/zip", answer.Content.Headers.ContentType?.MediaType);

        using var archive = new System.IO.Compression.ZipArchive(
            new MemoryStream(await answer.Content.ReadAsByteArrayAsync(cancellationToken)),
            System.IO.Compression.ZipArchiveMode.Read);

        // The manifest travels inside the archive, so a checksum never arrives separately from what it describes.
        Assert.Equal("manifest.json", archive.Entries[0].FullName);

        // A file inside the archive is named exactly as its own download names it - the supplier and the day, not "pack.docx". That is
        // the buyer's contract: unzipping produces what downloading each file would have produced, so the names come from the download
        // rather than from a second rule written here.
        foreach (var format in new[] { "docx", "pdf", "xlsx" })
        {
            var download = await _owner.GetAsync($"/api/packs/{id}/pack.{format}", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, download.StatusCode);
            var served = await download.Content.ReadAsByteArrayAsync(cancellationToken);

            var name = download.Content.Headers.ContentDisposition?.FileNameStar
                ?? download.Content.Headers.ContentDisposition?.FileName?.Trim('"');
            Assert.False(string.IsNullOrWhiteSpace(name));
            Assert.EndsWith($".{format}", name, StringComparison.OrdinalIgnoreCase);

            var entry = archive.GetEntry(name!);
            Assert.NotNull(entry);
            using var buffer = new MemoryStream();
            using (var stream = entry!.Open())
            {
                await stream.CopyToAsync(buffer, cancellationToken);
            }

            Assert.Equal(served, buffer.ToArray());
        }
    }

    [Fact]
    public async Task AStrangerGetsNothingAndAnotherAccountsPackDoesNotExist()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = Build("another-account");

        using var stranger = _factory!.CreateClient();
        stranger.DefaultRequestHeaders.Add("X-Sanf-Client", "web");
        var refused = await stranger.GetAsync($"/api/packs/{id}/manifest", cancellationToken);
        Assert.True(refused.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        // The pack was built for account-1 and this owner is a different account, so the id answers as if it did not exist.
        var other = await _owner.GetAsync($"/api/packs/{id}/manifest", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }
}

/// <summary>
/// The consolidated bundle over HTTP, which is the only test that can back the isolation claim: two suppliers this account built, with the
/// same file name in both, and one supplier built by another account that must not appear - not as a folder, and not inside the manifest.
/// </summary>
[Collection("live-database")]
public sealed class ConsolidatedBundleRouteTests : IAsyncLifetime
{
    private const string OwnerEmail = "owner@example.com";
    private const string OwnerPassword = "owner-password-1";

    private WebApplicationFactory<Program>? _factory;
    private string _connection = string.Empty;
    private HttpClient _owner = null!;

    public async ValueTask InitializeAsync()
    {
        _connection = LiveDatabase.SqlServer();
        var cancellationToken = TestContext.Current.CancellationToken;

        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        await using (var context = new SqlServerSanfBoxDbContext(options))
        {
            await context.Database.EnsureDeletedAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
        }

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:SanfBox", _connection);
            builder.UseSetting("Security:MasterKey", Convert.ToBase64String(new byte[32]));
            builder.UseSetting("Accounts:OwnerEmail", OwnerEmail);
            builder.UseSetting("Database:AutoMigrate", "false");
        });

        _owner = _factory.CreateClient();
        _owner.DefaultRequestHeaders.Add("X-Sanf-Client", "web");

        var signedIn = await _owner.PostAsJsonAsync("/api/auth/sign-in", new { email = OwnerEmail, password = OwnerPassword }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        _factory?.Dispose();

        if (!string.IsNullOrWhiteSpace(_connection))
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
            await using var context = new SqlServerSanfBoxDbContext(options);
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private async Task<string> OwnerAccountAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var draft = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf" } }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);

        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        await using var context = new SqlServerSanfBoxDbContext(options);
        return await context.PackageDrafts.AsNoTracking().Select(row => row.AccountId).FirstAsync(cancellationToken);
    }

    /// <summary>
    /// A cached pack as a real build leaves it: the bytes written to the file store, the paths recorded on the row, and the blobs empty -
    /// because that is what the store does, and a seed that carried the bytes on the row would hide exactly the defect this suite exists to
    /// catch, a bundle of empty documents that looks like a success.
    /// </summary>
    private async Task SeedAsync(string accountId, string supplier, string title, byte[] docx, byte[] pdf, DateTimeOffset builtAt)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var cache = _factory!.Services.GetRequiredService<SanfBox.Application.Suppliers.IPackCacheStore>();
        var files = _factory.Services.GetRequiredService<SanfBox.Infrastructure.Storage.PackFileStore>();

        await cache.SaveAsync(
            new SanfBox.Application.Suppliers.PackCacheEntry(
                "pack-" + supplier,
                accountId,
                SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
                supplier,
                Signal: null,
                ProductCount: 3,
                ImageCount: 0,
                SummaryJson: System.Text.Json.JsonSerializer.Serialize(new { supplier = new { title } }),
                Docx: [],
                Pdf: [],
                BuiltAt: builtAt,
                DocxPath: files.Save(docx, "docx"),
                PdfPath: files.Save(pdf, "pdf")),
            cancellationToken);
    }

    [Fact]
    public async Task OnlyThisAccountsSuppliersAreInItAndTwoSameNameFilesStayDistinct()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();
        var builtAt = new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2));

        await SeedAsync(account, "@supplier-one", "مورد أ", [1, 1, 1], [2, 2, 2], builtAt);
        await SeedAsync(account, "@supplier-two", "مورد ب", [3, 3, 3], [4, 4, 4], builtAt);
        await SeedAsync("another-account", "@supplier-three", "مورد ج", [9, 9, 9], [9, 9, 9], builtAt);

        var answer = await _owner.GetAsync("/api/packs/bundle.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);

        using var archive = new System.IO.Compression.ZipArchive(
            new MemoryStream(await answer.Content.ReadAsByteArrayAsync(cancellationToken)),
            System.IO.Compression.ZipArchiveMode.Read);

        var names = archive.Entries.Select(entry => entry.FullName).ToArray();

        // The other account's supplier is not in the archive at all - not as a folder, and not inside the manifest.
        Assert.DoesNotContain(names, name => name.StartsWith("@supplier-three", StringComparison.Ordinal));
        // Read the manifest as a document, not as text: the serializer escapes non-ASCII into \uXXXX, so a substring search over the raw
        // JSON would report a missing supplier that is present and correct. The buyer's manifest decodes fine; only a test that read the
        // bytes instead of the values would disagree.
        // Read the manifest as the type that produces it, not as text and not by a property name remembered from somewhere else: the
        // serializer escapes non-ASCII and the consolidated manifest's collection is "packs", so both a substring search and a guessed
        // property name have already made this test fail for reasons that had nothing to do with isolation. Deserializing fails loudly
        // if the shape ever changes.
        using (var manifest = archive.GetEntry("manifest.json")!.Open())
        {
            var parsed = await System.Text.Json.JsonSerializer.DeserializeAsync<SanfBox.Domain.Exporting.ConsolidatedManifest>(
                manifest,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web),
                cancellationToken);

            Assert.True(parsed is not null, "manifest.json could not be read as a ConsolidatedManifest, so its shape is not the one the type produces");
            Assert.Equal(2, parsed!.Packs.Count);

            // Both names, because they do different jobs: the title is what the buyer recognises on the folder, and the handle is what
            // a dispute is traced by. A manifest carrying only one of them is worse for the person receiving it either way.
            var titles = parsed.Packs.Select(pack => pack.Supplier).ToArray();
            var handles = parsed.Packs.Select(pack => pack.SupplierHandle).ToArray();

            Assert.Equal(["مورد أ", "مورد ب"], titles.OrderBy(title => title, StringComparer.Ordinal).ToArray());
            Assert.Equal(["@supplier-one", "@supplier-two"], handles.OrderBy(handle => handle, StringComparer.Ordinal).ToArray());
            Assert.DoesNotContain("مورد ج", titles);
            Assert.DoesNotContain("@supplier-three", handles);

            // Each supplier's own manifest is inside its own folder, so a checksum never arrives with no supplier against it.
            foreach (var folder in new[] { "@supplier-one", "@supplier-two" })
            {
                Assert.Contains(archive.Entries, entry => entry.FullName == folder + "/manifest.json");
            }

            Assert.DoesNotContain(archive.Entries, entry => entry.FullName.StartsWith("@supplier-three/", StringComparison.Ordinal));
        }

        // Two suppliers, each with its own folder, and the same file name in both - which is why the folders exist.
        Assert.Contains("@supplier-one/", string.Join(',', names), StringComparison.Ordinal);
        Assert.Contains("@supplier-two/", string.Join(',', names), StringComparison.Ordinal);

        var first = archive.Entries.Single(entry => entry.FullName.StartsWith("@supplier-one/", StringComparison.Ordinal) && entry.FullName.EndsWith(".docx", StringComparison.Ordinal));
        var second = archive.Entries.Single(entry => entry.FullName.StartsWith("@supplier-two/", StringComparison.Ordinal) && entry.FullName.EndsWith(".docx", StringComparison.Ordinal));
        Assert.NotEqual(first.FullName, second.FullName);

        using var firstBytes = new MemoryStream();
        using (var stream = first.Open())
        {
            await stream.CopyToAsync(firstBytes, cancellationToken);
        }

        // The comparison a buyer cares about: the bytes inside the bundle are the bytes the same pack's individual download serves. While the
        // bundle was built from the cache row's blobs - which the store deliberately keeps empty - this assertion is what would have failed,
        // with an empty document in the archive against a real one on the download.
        var single = await _owner.GetAsync("/api/packs/pack-@supplier-one/pack.docx", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, single.StatusCode);
        var singleBytes = await single.Content.ReadAsByteArrayAsync(cancellationToken);

        Assert.NotEmpty(singleBytes);
        Assert.Equal(singleBytes, firstBytes.ToArray());
    }
}

/// <summary>The manifest as the route answers it.</summary>
internal sealed record ManifestAnswer(string PackId, string Supplier, int? Version, string IssuedOn, List<ManifestFileAnswer> Files);

internal sealed record ManifestFileAnswer(string FileName, string Format, int Bytes, string Sha256);
