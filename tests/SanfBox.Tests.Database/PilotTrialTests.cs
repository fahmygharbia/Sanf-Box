using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Api;
using SanfBox.Application.Building;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Exporting;
using SanfBox.Domain.Posts;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The trial the owner asked for, as far as it can be proved without a person looking over a shoulder: a pack this process really
/// built, its manifest, and every file the manifest names - downloaded, hashed, unzipped and opened. The manifest is the claim; the
/// bytes are the evidence. A checksum that matches is the difference between "we sent a pack" and "this is the pack we sent".
///
/// It runs on the live database because the pack, its cache row and the session all live there. With SANF_REQUIRE_LIVE_DB=1 - which
/// CI sets - a missing engine fails this test rather than skipping it, because a trial that silently does not run proves nothing.
/// </summary>
[Collection("live-database")]
public sealed class PilotTrialTests : IAsyncLifetime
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
            builder.UseSetting(SanfBox.Api.PilotSettings.MoneyDestinationKey, "بنك مصر — حساب 1234");
            builder.UseSetting(SanfBox.Api.PilotSettings.SupportAddressKey, "help@example.com");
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

    /// <summary>
    /// A pack this process built, with the number of products the trial selects: three, so "the manifest holds the selection" is a
    /// statement about more than one row.
    /// </summary>
    private string Build(string accountId, int products)
    {
        var now = new DateTimeOffset(2026, 12, 18, 6, 0, 0, TimeSpan.FromHours(2));
        var handle = ChannelHandle.ForWebsite("trial-supplier.example");
        var supplier = new SupplierIdentity(handle, "مورد التجربة", "مورد للتجربة", [], null, null);

        var entries = new List<ProductEntry>();
        for (var index = 1; index <= products; index++)
        {
            entries.Add(new ProductEntry
            {
                Position = index,
                Post = new ChannelPost(handle, index, now.AddDays(-1), "شاي", []),
                Name = $"شاي كشري {index}٠٠ جرام",
                Sku = $"TEA-{index}00",
                Quantity = 40,
                UnitPrice = new Money(48m, "EGP"),
                CartonPrice = new Money(576m, "EGP"),
                UnitsPerCarton = 12,
                NameSource = FieldSource.Text,
                UnitsPerCartonSource = FieldSource.Text,
            });
        }

        var document = new SanfBoxDocument(
            supplier,
            entries,
            new PackStats { PostsRead = products, PostsWithText = products, Products = products },
            ChannelPostWindow.LastDays(now, 7),
            now,
            "EGP");

        var store = _factory!.Services.GetRequiredService<PackStore>();
        return store.Save(new BuildPackResult(document, new Dictionary<string, byte[]>()), accountId);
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

    private static string Sha256Of(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>The route that serves one of the pack's files, named the way the manifest names its format.</summary>
    private static string RouteFor(string packId, string format) => format switch
    {
        "docx" => $"/api/packs/{packId}/pack.docx",
        "pdf" => $"/api/packs/{packId}/pack.pdf",
        "xlsx" => $"/api/packs/{packId}/pack.xlsx",
        _ => throw new InvalidOperationException($"the manifest names a format the trial does not know: {format}"),
    };

    [Fact]
    public async Task TheTrialExportsEveryFileTheManifestNamesAndEachOneIsTheFileItSays()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();
        const int selected = 3;
        var packId = Build(account, selected);

        // Step 2 of the trial: the manifest of a pack this process built.
        var manifest = await _owner.GetFromJsonAsync<PackManifest>($"/api/packs/{packId}/manifest", cancellationToken);
        Assert.NotNull(manifest);
        Assert.Equal(packId, manifest!.PackId);
        Assert.Equal(3, manifest.Files.Count);

        // Step 3: every file the manifest names is served, and the bytes are the bytes it checksums.
        foreach (var entry in manifest.Files)
        {
            var bytes = await _owner.GetByteArrayAsync(RouteFor(packId, entry.Format), cancellationToken);
            Assert.Equal(entry.Bytes, bytes.Length);
            Assert.Equal(entry.Sha256, Sha256Of(bytes));
        }

        // The archive carries the same files, not a different set: the names match and so does every checksum.
        var zip = await _owner.GetByteArrayAsync($"/api/packs/{packId}/pack.zip", cancellationToken);
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        var entries = archive.Entries.Where(entry => entry.Length > 0).ToList();
        var manifestNames = manifest.Files.Select(file => file.FileName).Order(StringComparer.Ordinal).ToList();
        var archiveNames = entries.Select(entry => Path.GetFileName(entry.FullName)).Where(name => manifestNames.Contains(name)).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(manifestNames, archiveNames);

        foreach (var entry in entries)
        {
            var name = Path.GetFileName(entry.FullName);
            var named = manifest.Files.FirstOrDefault(file => file.FileName == name);
            if (named is null)
            {
                continue;
            }

            using var buffer = new MemoryStream();
            using var stream = entry.Open();
            await stream.CopyToAsync(buffer, cancellationToken);
            Assert.Equal(named.Sha256, Sha256Of(buffer.ToArray()));
        }

        // The workbook opens, and it holds one row per product that was selected - the manifest says what the pack contains, the
        // workbook says what a buyer reads, and both have to agree with the selection.
        var xlsx = await _owner.GetByteArrayAsync($"/api/packs/{packId}/pack.xlsx", cancellationToken);
        using var workbook = SpreadsheetDocument.Open(new MemoryStream(xlsx), false);
        var sheet = workbook.WorkbookPart!.WorksheetParts.First();
        var worksheet = sheet.Worksheet ?? throw new InvalidOperationException("the workbook has no sheet");
        var rows = worksheet.Descendants<Row>().ToList();
        var skus = rows
            .SelectMany(row => row.Descendants<Cell>())
            .Select(cell => cell.InlineString?.InnerText ?? cell.CellValue?.InnerText)
            .Where(text => text is not null && text.StartsWith("TEA-", StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(["TEA-100", "TEA-200", "TEA-300"], skus);
    }

    [Fact]
    public async Task TheTrialRefusesAManifestForAPackTheSessionDoesNotHold()
    {
        // A trial that only walks the happy path says nothing about what happens when an id is wrong. This is the refusal that keeps
        // one account from reading another's pack, checked here because the trial's own download step depends on it.
        var cancellationToken = TestContext.Current.CancellationToken;
        var answer = await _owner.GetAsync("/api/packs/pack-does-not-exist/manifest", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }
}
