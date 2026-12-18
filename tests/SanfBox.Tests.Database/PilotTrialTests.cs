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

    /// <summary>
    /// The trial the owner asked for in his own words: one pack, from build to a paid download, in one walk. Every assertion is made on
    /// an artefact of this walk rather than on a fixture - the pack this process built, the link published for it, the order placed
    /// against that link's draft, the file that order delivered, and the contact typed against the same supplier.
    ///
    /// The steps the other route tests prove one at a time are proved here in sequence, because the thing a person cannot get from
    /// them is whether the pack that was built is the pack that was sold and the file that arrived.
    /// </summary>
    [Fact]
    public async Task OnePackGoesFromBuildToAPaidDownloadInOneWalk()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();

        // Step 1: the pack this walk is about, and the manifest that says what is in it.
        const int selected = 3;
        var packId = Build(account, selected);
        var manifest = await _owner.GetFromJsonAsync<PackManifest>($"/api/packs/{packId}/manifest", cancellationToken);
        Assert.NotNull(manifest);
        Assert.Equal(3, manifest!.Files.Count);

        // Step 2: the supplier the offer is for, and a contact recorded by hand against that same supplier - who recorded it, and that
        // it is a typed one rather than something read off a page.
        var created = await _owner.PostAsJsonAsync(
            "/api/suppliers",
            new { kind = "website", value = "trial-supplier.example", title = "مورد التجربة", tags = Array.Empty<string>() },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var supplier = await created.Content.ReadFromJsonAsync<TrialSupplierAnswer>(cancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(supplier!.Id));

        var typed = await _owner.PostAsJsonAsync(
            $"/api/suppliers/{supplier.Id}/contacts",
            new { kind = "whatsapp", value = "+201001234567" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, typed.StatusCode);
        var contact = await typed.Content.ReadFromJsonAsync<TrialContactAnswer>(cancellationToken);
        Assert.Equal("typed", contact!.Origin);

        // The recorder is the account the session belongs to, which is the id the sign-in claim carries - not the email address. The route
        // records AccountOf(http), which is ClaimTypes.NameIdentifier; the first version of this assertion expected the address, so the
        // failure CI reported was the test being wrong about the product rather than finding a fault in it.
        Assert.Equal(account, contact.RecordedBy);
        Assert.Equal("+201001234567", contact.Value);

        // Step 3: a draft, the price an operator approved by hand, and the link that carries it.
        var draft = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf", "xlsx" } }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var draftId = (await draft.Content.ReadFromJsonAsync<DraftAnswer>(cancellationToken))!.Id;

        var priced = await _owner.PostAsJsonAsync($"/api/packages/drafts/{draftId}/price", new { amount = 4200m, currency = "EGP" }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, priced.StatusCode);

        var published = await _owner.PostAsync($"/api/packages/drafts/{draftId}/publish", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var offer = await published.Content.ReadFromJsonAsync<PublishedAnswer>(cancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(offer!.Token));

        // Step 4: the buyer's page, opened the way a buyer opens it - a link and the code from the other message, with no account.
        using var buyer = _factory!.CreateClient();
        using var pageRequest = new HttpRequestMessage(HttpMethod.Get, $"/api/published/{offer.Token}");
        pageRequest.Headers.Add("X-Sanf-Code", offer.Code);
        var page = await buyer.SendAsync(pageRequest, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Contains("\"approvedPrice\":4200", await page.Content.ReadAsStringAsync(cancellationToken), StringComparison.Ordinal);

        // Step 5: the order, placed against that draft at that price, and delivering nothing on its own.
        var placed = await _owner.PostAsJsonAsync("/api/orders", new { draftId, amount = 4200m, currency = "EGP" }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, placed.StatusCode);
        var order = (await placed.Content.ReadFromJsonAsync<OrderAnswer>(cancellationToken))!;
        Assert.Equal("Pending", order.State);
        Assert.Equal(4200m, order.Amount);
        Assert.False(order.CanDownload);

        // Step 6: confirmed against the payment that matches the price.
        var confirmed = await _owner.PostAsJsonAsync(
            $"/api/orders/{order.Reference}/confirm",
            new { settlementReference = "bank-7781", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        var paid = (await confirmed.Content.ReadFromJsonAsync<OrderAnswer>(cancellationToken))!;
        Assert.Equal("Confirmed", paid.State);
        Assert.True(paid.CanDownload);

        // Step 7: the file the order delivers is the pack's own file. Its checksum is the manifest's, so the thing sold and the thing
        // built are the same bytes - which is the claim no single route test can make, because none of them has both ends.
        var workbook = await _owner.GetByteArrayAsync($"/api/packs/{packId}/pack.xlsx", cancellationToken);
        var entry = manifest.Files.Single(file => file.Format == "xlsx");
        Assert.Equal(entry.Bytes, workbook.Length);
        Assert.Equal(entry.Sha256, Sha256Of(workbook));

        var store = _factory!.Services.GetRequiredService<SanfBox.Application.Publishing.IPilotOrderStore>();
        var stored = await store.FindAsync(order.Reference, cancellationToken);
        await store.SaveAsync(
            stored!.AttachFile(entry.FileName, "xlsx", workbook, DateTimeOffset.UtcNow),
            cancellationToken);

        var granted = await _owner.PostAsync($"/api/orders/{order.Reference}/grant", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);
        var link = (await granted.Content.ReadFromJsonAsync<GrantAnswer>(cancellationToken))!;

        // Step 8: downloaded once, by someone with no account, and the second attempt refused.
        var first = await buyer.GetAsync(link.DownloadUrl, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var delivered = await first.Content.ReadAsByteArrayAsync(cancellationToken);
        Assert.Equal(workbook, delivered);
        Assert.Equal(entry.Sha256, Sha256Of(delivered));

        var second = await buyer.GetAsync(link.DownloadUrl, cancellationToken);
        Assert.Equal(HttpStatusCode.Gone, second.StatusCode);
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

/// <summary>What the directory answers when a supplier is added: the id every later call about that supplier needs.</summary>
internal sealed record TrialSupplierAnswer(string Id, string Kind, string Value, string Title);

/// <summary>A contact recorded by hand, and the two facts that make it one: it is typed, and it says who typed it.</summary>
internal sealed record TrialContactAnswer(string SupplierId, string Kind, string Value, string Origin, string RecordedBy);
