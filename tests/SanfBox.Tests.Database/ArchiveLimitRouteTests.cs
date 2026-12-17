using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SanfBox.Api;
using SanfBox.Application.Building;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The export limit where a person meets it: over HTTP, on the archive routes themselves. The store tests prove the counter refuses; this
/// proves the routes are wired to it and answer with the refusal instead of handing out a free export, and that the allowance is per hour
/// rather than per account forever.
/// </summary>
[Collection("live-database")]
public sealed class ArchiveLimitRouteTests : IAsyncLifetime
{
    private const string OwnerEmail = "owner@example.com";
    private const string OwnerPassword = "owner-password-1";

    /// <summary>Small enough that the limit is reached in two requests instead of thirty.</summary>
    private const int ExportsPerHour = 2;

    /// <summary>Fewer rows than the seeded pack carries, so the row ceiling is what refuses rather than the export count.</summary>
    private const int RowsAllowed = 3;

    /// <summary>Fewer pictures than the seeded pack carries, so the image ceiling is what refuses.</summary>
    private const int ImagesAllowed = 2;

    private WebApplicationFactory<Program>? _factory;
    private string _connection = string.Empty;
    private HttpClient _owner = null!;
    private readonly MovableClock _clock = new(new DateTimeOffset(2026, 12, 17, 19, 0, 0, TimeSpan.Zero));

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
            builder.UseSetting("Quotas:ExportsPerHour", ExportsPerHour.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("Quotas:Rows", RowsAllowed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("Quotas:Images", ImagesAllowed.ToString(System.Globalization.CultureInfo.InvariantCulture));

            // The hour is the thing under test, so the clock is the test's rather than the machine's: a suite that waited for a real
            // hour boundary would be a suite nobody runs.
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(_clock);
            });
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

    [Fact]
    public async Task TheArchiveRouteRefusesPastTheLimitInTheMerchantsWordsAndTheNextHourStartsFresh()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = Build(await OwnerAccountAsync());

        for (var spent = 0; spent < ExportsPerHour; spent++)
        {
            var allowed = await _owner.GetAsync($"/api/packs/{id}/pack.zip", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        var refused = await _owner.GetAsync($"/api/packs/{id}/pack.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);

        // The sentence is the merchant's, not a status code with nothing behind it: it names the limit in the same words the settings
        // screen uses, and it is Arabic with folded digits like every other sentence the product shows.
        var body = await refused.Content.ReadFromJsonAsync<ErrorAnswer>(cancellationToken);
        Assert.NotNull(body?.Error);
        Assert.Contains("حد التصدير", body!.Error, StringComparison.Ordinal);
        Assert.Contains("٢", body.Error, StringComparison.Ordinal);

        // The refusal is the counter, not the route: every other way to take the same pack's bytes from the same account inside the same
        // hour is refused too. A single file left unguarded is the second counting path one layer down - a merchant refused the archive
        // would simply fetch the .docx, and the limit would mean nothing.
        foreach (var format in new[] { "docx", "pdf", "xlsx" })
        {
            var singleFile = await _owner.GetAsync($"/api/packs/{id}/pack.{format}", cancellationToken);
            Assert.Equal(HttpStatusCode.TooManyRequests, singleFile.StatusCode);
        }

        // The next hour is a new window, so the same account exports again without anyone resetting anything.
        _clock.Now = _clock.Now.AddHours(1);
        var nextHour = await _owner.GetAsync($"/api/packs/{id}/pack.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, nextHour.StatusCode);
    }

    [Fact]
    public async Task TheConsolidatedArchiveIsCountedByTheSameCounter()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();
        var builtAt = new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2));

        await SeedCachedAsync(account, "@supplier-one", "مورد أ", [1, 1, 1], [2, 2, 2], builtAt);

        for (var spent = 0; spent < ExportsPerHour; spent++)
        {
            var allowed = await _owner.GetAsync("/api/packs/bundle.zip", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        var refused = await _owner.GetAsync("/api/packs/bundle.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);

        // And the per-pack route answers from the same counter: spending the allowance on the consolidated archive spends it everywhere.
        var id = Build(account);
        var other = await _owner.GetAsync($"/api/packs/{id}/pack.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, other.StatusCode);
    }

    [Fact]
    public async Task AnExportPastTheRowCeilingIsRefusedAndDoesNotSpendAnExportSlot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();

        // A pack the cache records with more rows than the account may export. The count comes from the cache row, which is where the
        // build wrote how many products it produced.
        await SeedCachedWithRowsAsync(account, "@supplier-rows", "مورد صفوف", rows: RowsAllowed + 3);

        var refused = await _owner.GetAsync("/api/packs/bundle.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorAnswer>(cancellationToken);
        Assert.Contains("حد الصفوف", body!.Error!, StringComparison.Ordinal);

        // And the refusal did not eat the hour's export allowance: the limit is still there to spend on something that fits.
        Assert.Equal(0, await UsageCountAsync(account, cancellationToken));
    }

    [Fact]
    public async Task AnExportPastTheImageCeilingIsRefusedAndTheCountComesFromTheBuild()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();

        // One row, too many pictures: the row ceiling passes and the image ceiling is what refuses, so the two are not the same check.
        await SeedCachedWithRowsAsync(account, "@supplier-pictures", "مورد صور", rows: 1, images: ImagesAllowed + 3);

        var refused = await _owner.GetAsync("/api/packs/bundle.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorAnswer>(cancellationToken);
        Assert.Contains("حد الصور", body!.Error!, StringComparison.Ordinal);

        // And the refusal left the hour's export allowance untouched, like the row ceiling's.
        Assert.Equal(0, await UsageCountAsync(account, cancellationToken));
    }

    [Fact]
    public async Task APackWithNoRecordedCountIsRefusedRatherThanWavedThrough()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();

        // A row written before the counts existed: no recorded rows and no recorded pictures. Both ceilings refuse it, because an
        // unmeasurable export is not the same thing as a small one.
        await SeedCachedWithRowsAsync(account, "@supplier-unrecorded", "مورد قديم", rows: 0, images: null);

        var refused = await _owner.GetAsync("/api/packs/bundle.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorAnswer>(cancellationToken);
        Assert.Contains("مش متسجل فيه عدد الصفوف", body!.Error!, StringComparison.Ordinal);
    }

    /// <summary>
    /// A channel handle as the build itself would record it, so a seed cannot agree or disagree with the route by accident.
    /// </summary>
    private static string Canonical(string supplier) =>
        SanfBox.Domain.Channels.ChannelHandle.TryCreate(supplier, out var handle, out _) ? handle.Value : supplier;

    /// <summary>A cached pack with a recorded row count, which is what the row ceiling reads.</summary>
    private async Task SeedCachedWithRowsAsync(string accountId, string supplier, string title, int rows, int? images = 0)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var cache = _factory!.Services.GetRequiredService<SanfBox.Application.Suppliers.IPackCacheStore>();
        var files = _factory.Services.GetRequiredService<SanfBox.Infrastructure.Storage.PackFileStore>();

        await cache.SaveAsync(
            new SanfBox.Application.Suppliers.PackCacheEntry(
                "pack-" + supplier,
                accountId,
                SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
                Canonical(supplier),
                Signal: null,
                ProductCount: rows,
                ImageCount: images,
                SummaryJson: System.Text.Json.JsonSerializer.Serialize(new { supplier = new { title } }),
                // The bytes go to the file store and the row keeps the paths, exactly as a real build leaves it - a seed that carried the
                // bytes on the row would pass against a reader that never looked at the path.
                Docx: [],
                Pdf: [],
                BuiltAt: new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2)),
                DocxPath: files.Save([1, 1, 1], "docx"),
                PdfPath: files.Save([2, 2, 2], "pdf")),
            cancellationToken);
    }

    /// <summary>How many exports this account has spent in the window the test's clock is in.</summary>
    private async Task<int> UsageCountAsync(string accountId, CancellationToken cancellationToken)
    {
        var usage = _factory!.Services.GetRequiredService<SanfBox.Application.Settings.IAccountUsageStore>();
        var window = SanfBox.Application.Settings.AccountUsageWindow.Hour(
            SanfBox.Application.Settings.AccountUsageWindow.ExportPrefix,
            _clock.GetUtcNow());

        return await usage.CountAsync(accountId, window, cancellationToken);
    }

    /// <summary>A pack this process built, so the archive carries bytes that exist rather than a stub.</summary>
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

    /// <summary>A cached pack, which is what the consolidated archive reads: the per-supplier folders come from the cache, not from a build.</summary>
    private async Task SeedCachedAsync(string accountId, string supplier, string title, byte[] docx, byte[] pdf, DateTimeOffset builtAt)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var cache = _factory!.Services.GetRequiredService<SanfBox.Application.Suppliers.IPackCacheStore>();
        var files = _factory.Services.GetRequiredService<SanfBox.Infrastructure.Storage.PackFileStore>();

        await cache.SaveAsync(
            new SanfBox.Application.Suppliers.PackCacheEntry(
                "pack-" + supplier,
                accountId,
                SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
                Canonical(supplier),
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

    /// <summary>The account id the owner's session carries, learned from a draft rather than assumed.</summary>
    private async Task<string> OwnerAccountAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var draft = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf" } }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);

        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        await using var context = new SqlServerSanfBoxDbContext(options);
        return await context.PackageDrafts.AsNoTracking().Select(row => row.AccountId).FirstAsync(cancellationToken);
    }

    private sealed record ErrorAnswer(string? Error);

    /// <summary>A clock the test moves, so "the next hour" is a fact rather than an hour of waiting.</summary>
    private sealed class MovableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
