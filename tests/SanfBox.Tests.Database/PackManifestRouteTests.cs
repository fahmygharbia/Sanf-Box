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
        Assert.Equal(
            ["manifest.json", "pack.docx", "pack.pdf", "pack.xlsx"],
            archive.Entries.Select(entry => entry.FullName).ToArray());

        // And the bytes inside are the bytes the individual downloads serve, not a re-render.
        foreach (var format in new[] { "docx", "pdf", "xlsx" })
        {
            var download = await _owner.GetAsync($"/api/packs/{id}/pack.{format}", cancellationToken);
            var served = await download.Content.ReadAsByteArrayAsync(cancellationToken);

            using var entry = archive.GetEntry($"pack.{format}")!.Open();
            using var buffer = new MemoryStream();
            await entry.CopyToAsync(buffer, cancellationToken);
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

/// <summary>The manifest as the route answers it.</summary>
internal sealed record ManifestAnswer(string PackId, string Supplier, int? Version, string IssuedOn, List<ManifestFileAnswer> Files);

internal sealed record ManifestFileAnswer(string FileName, string Format, int Bytes, string Sha256);
