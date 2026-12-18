using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Api;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The source ceiling over HTTP, on both routes that start a build. The ceiling counts what the account has actually built from, so the
/// only way to prove it is to seed the cache it counts and then ask each route for one more source than the limit allows.
/// </summary>
[Collection("live-database")]
public sealed class SourceCeilingRouteTests : IAsyncLifetime
{
    private const string OwnerEmail = "owner@example.com";
    private const string OwnerPassword = "owner-password-1";

    /// <summary>Two sources allowed, so the third is the one that has to be refused.</summary>
    private const int SourcesAllowed = 2;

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
            builder.UseSetting("Quotas:Sources", SourcesAllowed.ToString(System.Globalization.CultureInfo.InvariantCulture));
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
    public async Task ABuildOfANewSourceIsRefusedAtTheCeilingAndABuildOfAnExistingOneIsNot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();
        var builtAt = new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2));

        await SeedCachedAsync(account, "@supplier-one", "مورد أ", builtAt);
        await SeedCachedAsync(account, "@supplier-two", "مورد ب", builtAt);

        // A third source is one past the ceiling, and the refusal is the merchant's sentence with the number in force.
        var refused = await _owner.PostAsJsonAsync("/api/packs", new { channel = "@supplier-three", days = 7, maxPosts = 100 }, cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorAnswer>(cancellationToken);
        Assert.Contains("حد المصادر", body!.Error!, StringComparison.Ordinal);
        Assert.Contains("٢", body.Error!, StringComparison.Ordinal);

        // Building again from a source already built is not "one more source": the ceiling counts sources, not builds.
        var allowed = await _owner.PostAsJsonAsync("/api/packs", new { channel = "@supplier-one", days = 7, maxPosts = 100 }, cancellationToken);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
    }

    [Fact]
    public async Task ACacheRowFromBeforeTheCanonicalFormIsTheSameSourceAndNotANewOne()
    {
        // The cache stores the source as it was written, and the ceiling derives each key from that value. A row written
        // before a source value was canonicalised - "@supplier-one" kept as typed - has to answer for the same source as a
        // build of "@supplier-one" today, or the account's own source would count twice against its ceiling.
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();
        var builtAt = new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2));

        await SeedCachedAsync(account, "@supplier-one", "مورد أ", builtAt, asStoredBeforeCanonicalForm: true);
        await SeedCachedAsync(account, "@supplier-two", "مورد ب", builtAt, asStoredBeforeCanonicalForm: true);

        var allowed = await _owner.PostAsJsonAsync("/api/packs", new { channel = "@supplier-one", days = 7, maxPosts = 100 }, cancellationToken);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);

        // A source that really is new is still refused, which is what says the count did not collapse to nothing.
        var refused = await _owner.PostAsJsonAsync("/api/packs", new { channel = "@supplier-three", days = 7, maxPosts = 100 }, cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
    }

    [Fact]
    public async Task TheSuppliersOwnDownloadRouteIsHeldToTheSameCeiling()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = await OwnerAccountAsync();
        var builtAt = new DateTimeOffset(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2));

        await SeedCachedAsync(account, "@supplier-one", "مورد أ", builtAt);
        await SeedCachedAsync(account, "@supplier-two", "مورد ب", builtAt);

        var suppliers = _factory!.Services.GetRequiredService<SanfBox.Application.Suppliers.ISupplierStore>();
        var supplier = await suppliers.CreateAsync(
            SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
            "@supplier-four",
            "مورد د",
            [],
            OwnerEmail,
            cancellationToken);

        // This route builds inside the request, so a refusal is the only outcome the test can assert without a network read.
        var refused = await _owner.PostAsync($"/api/suppliers/{supplier.Id}/download", null, cancellationToken);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        var body = await refused.Content.ReadFromJsonAsync<ErrorAnswer>(cancellationToken);
        Assert.Contains("حد المصادر", body!.Error!, StringComparison.Ordinal);
    }

    /// <summary>
    /// A channel handle as the build itself would record it. The cache stores the canonical handle, so a seed that stored the raw string
    /// could agree with the route by accident or disagree by accident - neither of which would tell anyone anything about the ceiling.
    /// </summary>
    private static string Canonical(string supplier) =>
        SanfBox.Domain.Channels.ChannelHandle.TryCreate(supplier, out var handle, out _) ? handle.Value : supplier;

    private async Task SeedCachedAsync(string accountId, string supplier, string title, DateTimeOffset builtAt, bool asStoredBeforeCanonicalForm = false)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var cache = _factory!.Services.GetRequiredService<SanfBox.Application.Suppliers.IPackCacheStore>();
        var files = _factory.Services.GetRequiredService<SanfBox.Infrastructure.Storage.PackFileStore>();

        await cache.SaveAsync(
            new SanfBox.Application.Suppliers.PackCacheEntry(
                "pack-" + supplier,
                accountId,
                SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
                asStoredBeforeCanonicalForm ? supplier : Canonical(supplier),
                Signal: null,
                ProductCount: 3,
                ImageCount: 0,
                SummaryJson: System.Text.Json.JsonSerializer.Serialize(new { supplier = new { title } }),
                // Real files on disk with the paths on the row, the way a build leaves it: a row carrying the bytes would pass against a
                // reader that never opened a path.
                Docx: [],
                Pdf: [],
                BuiltAt: builtAt,
                DocxPath: files.Save([1, 1, 1], "docx"),
                PdfPath: files.Save([2, 2, 2], "pdf")),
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
}
