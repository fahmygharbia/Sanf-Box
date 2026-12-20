using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The routes over HTTP, against a real SQL Server: sign-in sets the cookie, an undefined value is refused at the
/// door, a supplier with history will not delete, hiding removes a supplier from the visible list, and a second
/// account that is not an admin is refused the admin surface. The API is the one the app runs, with only the
/// connection string, the key and the owner email pointed at the test database.
/// </summary>
[Collection("live-database")]
public sealed class AuthenticatedRouteTests : IAsyncLifetime
{
    private const string OwnerEmail = "owner@example.com";
    private const string OwnerPassword = "owner-password-1";
    private const string SecondEmail = "second@example.com";
    private const string SecondPassword = "second-password-1";
    private const string OtherAdminEmail = "other-admin@example.com";
    private const string OtherAdminPassword = "other-admin-password-1";

    /// <summary>
    /// The upload ceiling this fixture gives the app, so an oversize upload can be tested with a body of a few
    /// kilobytes instead of twenty-five megabytes. The refusal is the same code path either way.
    /// </summary>
    private const long UploadCap = 8192;

    private const string ClientHeader = "X-Sanf-Client";
    private const string ClientValue = "web";

    private WebApplicationFactory<Program>? _factory;
    private string _connection = string.Empty;
    private HttpClient _owner = null!;
    private HttpClient _second = null!;
    private HttpClient _otherAdmin = null!;

    public async ValueTask InitializeAsync()
    {
        _connection = LiveDatabase.SqlServer();
        var cancellationToken = TestContext.Current.CancellationToken;

        // A schema of its own, created before the app starts so the app is not the thing under test for that.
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

            // A small upload ceiling for this fixture: an oversize upload can then be tested with a body of a few
            // kilobytes instead of twenty-five megabytes, and the refusal is the same code path.
            builder.UseSetting("Importing:MaxUploadBytes", UploadCap.ToString(System.Globalization.CultureInfo.InvariantCulture));
        });

        _owner = _factory.CreateClient();
        _owner.DefaultRequestHeaders.Add(ClientHeader, ClientValue);
        await ExpectAsync(
            await _owner.PostAsJsonAsync("/api/auth/sign-in", new { email = OwnerEmail, password = OwnerPassword }, cancellationToken),
            HttpStatusCode.OK,
            "the owner signs in");

        // A second account, allowed by the owner and not an admin. Its first sign-in sets its password.
        await ExpectAsync(
            await _owner.PostAsJsonAsync("/api/accounts", new { email = SecondEmail, role = "User", allowance = 5 }, cancellationToken),
            HttpStatusCode.OK,
            "the owner allows a second account");

        _second = _factory.CreateClient();
        _second.DefaultRequestHeaders.Add(ClientHeader, ClientValue);
        await ExpectAsync(
            await _second.PostAsJsonAsync("/api/auth/sign-in", new { email = SecondEmail, password = SecondPassword }, cancellationToken),
            HttpStatusCode.OK,
            "the second account signs in for the first time");

        // A second admin: the console's routes answer for the account that is signed in, so proving that one admin cannot reach
        // another's record needs two accounts that are both allowed in.
        await ExpectAsync(
            await _owner.PostAsJsonAsync("/api/accounts", new { email = OtherAdminEmail, role = "Admin", allowance = 5 }, cancellationToken),
            HttpStatusCode.OK,
            "the owner allows a second admin");

        _otherAdmin = _factory.CreateClient();
        _otherAdmin.DefaultRequestHeaders.Add(ClientHeader, ClientValue);
        await ExpectAsync(
            await _otherAdmin.PostAsJsonAsync("/api/auth/sign-in", new { email = OtherAdminEmail, password = OtherAdminPassword }, cancellationToken),
            HttpStatusCode.OK,
            "the second admin signs in for the first time");
    }

    public async ValueTask DisposeAsync()
    {
        // A build started through /api/packs runs past the request that started it, so it can still be holding the
        // database when the fixture drops it. Dropping it under a running worker fails intermittently, and it fails on
        // whichever test happened to start a build, which is why the fix belongs here and not in one test.
        await StopBuildsAsync();

        if (_factory is not null)
        {
            _factory.Dispose();
        }

        if (!string.IsNullOrWhiteSpace(_connection))
        {
            // Every pooled connection is closed before the database is taken away; a pool is not the app's to keep.
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();

            var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
            await using var context = new SqlServerSanfBoxDbContext(options);
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// Cancels every build this fixture left running and waits for the registry to say each one finished. A build that
    /// will not stop is a failure with its id, not something to discover later as a database that will not drop.
    /// </summary>
    private async Task StopBuildsAsync()
    {
        var registry = _factory?.Services.GetService<SanfBox.Api.BuildProgressRegistry>();
        if (registry is null)
        {
            return;
        }

        foreach (var id in registry.Unfinished())
        {
            try
            {
                await _owner.PostAsync($"/api/packs/{id}/cancel", content: null, CancellationToken.None);
            }
            catch (Exception exception) when (exception is HttpRequestException or ObjectDisposedException or InvalidOperationException)
            {
                // The host may already be on its way down; the wait below is what decides whether the build stopped.
            }
        }

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && registry.Unfinished().Count > 0)
        {
            await Task.Delay(100, CancellationToken.None);
        }

        var stubborn = registry.Unfinished();
        Assert.True(
            stubborn.Count == 0,
            $"a build was still running after the fixture cancelled it and waited 30 seconds: {string.Join(", ", stubborn)}");
    }

    [Fact]
    public async Task AnUndefinedVisibilityIsRefusedOverHttp()
    {
        var id = await NewSupplierAsync("undefined-visibility");

        var refused = await _owner.PostAsJsonAsync(
            $"/api/directory/{id}/visibility",
            new { visibility = "2", reason = "hand-written body" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task APostedNumberThatNamesNothingIsRefusedForASourceToo()
    {
        var id = await NewSupplierAsync("undefined-kind");

        var refused = await _owner.PostAsJsonAsync(
            $"/api/directory/{id}/sources",
            new { kind = "9", value = "@somewhere", status = "Proposed" },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task AHiddenSupplierIsNotInTheVisibleListAndAChangePutsItThere()
    {
        var id = await NewSupplierAsync("hiding-over-http");
        var cancellationToken = TestContext.Current.CancellationToken;

        var before = await _owner.GetFromJsonAsync<List<DirectoryRow>>("/api/directory?visible=true", cancellationToken);
        Assert.DoesNotContain(before!, row => row.Id == id);

        var shown = await _owner.PostAsJsonAsync($"/api/directory/{id}/visibility", new { visibility = "Visible", reason = "goes live" }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);

        var after = await _owner.GetFromJsonAsync<List<DirectoryRow>>("/api/directory?visible=true", cancellationToken);
        Assert.Contains(after!, row => row.Id == id);
    }

    [Fact]
    public async Task DeletingASupplierWithHistoryIsRefusedAndOneWithoutHistoryGoes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var withHistory = await NewSupplierAsync("kept-over-http");
        var shown = await _owner.PostAsJsonAsync($"/api/directory/{withHistory}/visibility", new { visibility = "Visible", reason = "goes live" }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);

        var refused = await _owner.DeleteAsync($"/api/suppliers/{withHistory}", cancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);

        var trail = await _owner.GetFromJsonAsync<List<AuditRow>>($"/api/directory/{withHistory}/audit", cancellationToken);
        Assert.NotEmpty(trail!);
        Assert.All(trail!, row => Assert.False(string.IsNullOrWhiteSpace(row.Actor)));

        var withoutHistory = await NewSupplierAsync("gone-over-http");
        var removed = await _owner.DeleteAsync($"/api/suppliers/{withoutHistory}", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
    }

    [Fact]
    public async Task ASecondAccountIsRefusedTheAdminSurfaceAndKeptOutOfTheDirectory()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var refused = await _second.GetAsync("/api/directory", cancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        var refusedDelete = await _second.DeleteAsync("/api/suppliers/anything", cancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, refusedDelete.StatusCode);

        // The same route the owner holds, so the refusal is about who is asking and not about the route.
        var allowedForOwner = await _owner.GetAsync("/api/directory", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, allowedForOwner.StatusCode);
    }

    [Fact]
    public async Task AMutationWithoutTheClientHeaderIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // The sign-in itself is a mutation, so it carries the header like the screen's does. The first version of
        // this test signed in without it, was refused at the door and never reached the mutation it meant to test.
        var client = _factory!.CreateClient();
        client.DefaultRequestHeaders.Add(ClientHeader, ClientValue);
        await ExpectAsync(
            await client.PostAsJsonAsync("/api/auth/sign-in", new { email = OwnerEmail, password = OwnerPassword }, cancellationToken),
            HttpStatusCode.OK,
            "the owner signs in");

        // Signed in as the owner, and still refused: the second lock is about where the request came from.
        client.DefaultRequestHeaders.Remove(ClientHeader);
        var refused = await client.PostAsJsonAsync(
            "/api/directory/any-supplier/visibility",
            new { visibility = "Visible", reason = "no header" },
            cancellationToken);

        await ExpectAsync(refused, HttpStatusCode.Forbidden, "a mutation without the client header");
        var body = await refused.Content.ReadAsStringAsync(cancellationToken);
        Assert.Contains("مش جاي من الشاشة", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SigningOutEndsTheSession()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var client = _factory!.CreateClient();
        client.DefaultRequestHeaders.Add(ClientHeader, ClientValue);
        var signIn = await client.PostAsJsonAsync("/api/auth/sign-in", new { email = OwnerEmail, password = OwnerPassword }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, signIn.StatusCode);

        var signOut = await client.PostAsync("/api/auth/sign-out", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, signOut.StatusCode);

        var after = await client.GetAsync("/api/directory", cancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, after.StatusCode);
    }

    /// <summary>
    /// A failure here has to carry the server's own words. The first version of this file asserted the status alone,
    /// so a 400 from the accounts route cost a whole CI round trip to learn nothing.
    /// </summary>
    private static async Task ExpectAsync(HttpResponseMessage response, HttpStatusCode expected, string what)
    {
        if (response.StatusCode == expected)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Fail($"{what}: expected {(int)expected} {expected}, got {(int)response.StatusCode} {response.StatusCode}. The server said: {body}");
    }

    [Fact]
    public async Task AStoreAddressOnThisMachineIsRefusedBeforeAnyBuildStarts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var refused = await _owner.PostAsJsonAsync(
            "/api/packs",
            new { store = "http://127.0.0.1:8080/" },
            cancellationToken);

        await ExpectAsync(refused, HttpStatusCode.BadRequest, "a store address that points at this machine");
        var body = await refused.Content.ReadAsStringAsync(cancellationToken);
        Assert.Contains("error", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RepeatedSignInAttemptsEndInTooManyRequests()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var client = _factory!.CreateClient();
        client.DefaultRequestHeaders.Add(ClientHeader, ClientValue);

        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var response = await client.PostAsJsonAsync(
                "/api/auth/sign-in",
                new { email = "nobody@example.com", password = "not-the-password" },
                cancellationToken);
            statuses.Add(response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                Assert.True(response.Headers.Contains("Retry-After"), "a 429 has to say when to come back");
                break;
            }
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
        Assert.All(statuses.Take(statuses.Count - 1), status => Assert.NotEqual(HttpStatusCode.TooManyRequests, status));
    }

    [Fact]
    public async Task ASecondAccountIsRefusedEveryAdminRouteItTries()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var allow = await _second.PostAsJsonAsync("/api/accounts", new { email = "third@example.com", role = "User", allowance = 1 }, cancellationToken);
        await ExpectAsync(allow, HttpStatusCode.Forbidden, "a second account allowing another account");

        var list = await _second.GetAsync("/api/accounts", cancellationToken);
        await ExpectAsync(list, HttpStatusCode.Forbidden, "a second account reading the account list");

        var settings = await _second.PutAsJsonAsync("/api/settings", new { tableSampleSize = 50 }, cancellationToken);
        await ExpectAsync(settings, HttpStatusCode.Forbidden, "a second account changing settings");
    }

    /// <summary>
    /// The cache screen reads three numbers and writes one, so the route has to answer all three or the screen cannot say
    /// where the number in force came from. The save is the whole settings row, which is what the route takes, and the
    /// value it refuses is refused with a sentence rather than stored.
    /// </summary>
    [Fact]
    public async Task TheCacheHoursAreTheNumberInForceAndOnlyAnAdminCanChangeThem()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var before = await _owner.GetFromJsonAsync<SettingsView>("/api/settings", cancellationToken);
        Assert.NotNull(before);

        // Nobody has chosen yet, so the configured default is what the build obeys - and the screen can say so.
        Assert.Null(before!.SupplierCacheHours);
        Assert.Equal(before.SupplierCacheHoursDefault, before.SupplierCacheHoursInForce);
        Assert.True(before.CacheHoursRange.Min >= 1);
        Assert.True(before.CacheHoursRange.Max > before.CacheHoursRange.Min);

        // His own number, written through the route the page uses: the whole row goes back, one field changed.
        var saved = await _owner.PutAsJsonAsync(
            "/api/settings",
            new
            {
                tableSampleSize = before.TableSampleSize,
                countEmptySearches = before.CountEmptySearches,
                localOnly = before.LocalOnly,
                geminiEnabled = before.GeminiEnabled,
                cloudflareEnabled = before.CloudflareEnabled,
                supplierCacheHours = 2,
            },
            cancellationToken);
        await ExpectAsync(saved, HttpStatusCode.OK, "the owner sets the cache hours");

        var after = await _owner.GetFromJsonAsync<SettingsView>("/api/settings", cancellationToken);
        Assert.NotNull(after);
        Assert.Equal(2, after!.SupplierCacheHours);
        Assert.Equal(2, after.SupplierCacheHoursInForce);

        // A number outside the range is refused, and the stored value is what it was: a refused save must not half-apply.
        var refusedValue = await _owner.PutAsJsonAsync(
            "/api/settings",
            new
            {
                tableSampleSize = before.TableSampleSize,
                countEmptySearches = before.CountEmptySearches,
                localOnly = before.LocalOnly,
                geminiEnabled = before.GeminiEnabled,
                cloudflareEnabled = before.CloudflareEnabled,
                supplierCacheHours = 0,
            },
            cancellationToken);
        await ExpectAsync(refusedValue, HttpStatusCode.BadRequest, "a cache window of zero hours");

        var stillTwo = await _owner.GetFromJsonAsync<SettingsView>("/api/settings", cancellationToken);
        Assert.Equal(2, stillTwo!.SupplierCacheHoursInForce);

        // Emptying the cache is the other half of this screen, and it is admin-only for the same reason: it changes what
        // every other person's next build does.
        await ExpectAsync(
            await _second.DeleteAsync("/api/cache", cancellationToken),
            HttpStatusCode.Forbidden,
            "a second account emptying the cache");
        await ExpectAsync(
            await _owner.DeleteAsync("/api/cache", cancellationToken),
            HttpStatusCode.OK,
            "the owner emptying the cache");
    }

    [Fact]
    public async Task AnOfferSavedThroughTheApiComesBackForItsOwner()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var created = await _owner.PostAsJsonAsync(
            "/api/catalogue/offers",
            new { supplierId = "supplier-1", sku = "SKU-1", title = "شامبو جوز الهند", variant = "red", saleUnit = "piece", unitsPerCarton = 12, minimumOrder = 6, stock = "Known", stockQuantity = 4 },
            cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "saving an offer");
        var offer = await created.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);
        Assert.NotNull(offer);

        var fetched = await _owner.GetFromJsonAsync<CatalogueOfferRow>($"/api/catalogue/offers/{offer!.Id}", cancellationToken);
        Assert.Equal("SKU-1", fetched!.Sku);
        Assert.Equal("Known", fetched.Stock);
        Assert.Equal(4, fetched.StockQuantity);

        var listed = await _owner.GetFromJsonAsync<List<CatalogueOfferRow>>("/api/catalogue/offers", cancellationToken);
        Assert.Contains(listed!, row => row.Id == offer.Id);
    }

    [Fact]
    public async Task TheJobsQueueIsAdminOnlyAndShapedForTheScreen()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // The screen reads count and jobs[]. It also depends on every field being there: a missing one renders as an
        // empty cell that looks like "nothing happened" rather than "the API did not send it".
        var answer = await _owner.GetFromJsonAsync<JobsView>("/api/jobs?limit=5", cancellationToken);
        Assert.NotNull(answer);
        Assert.True(answer!.Count >= 0);

        foreach (var job in answer.Jobs)
        {
            Assert.False(string.IsNullOrWhiteSpace(job.Id));
            Assert.False(string.IsNullOrWhiteSpace(job.Kind));
            Assert.False(string.IsNullOrWhiteSpace(job.Status));
        }

        // A signed-in account that is not an admin gets nothing: the queue spans every account's work.
        var refused = await _second.GetAsync("/api/jobs", cancellationToken);
        await ExpectAsync(refused, HttpStatusCode.Forbidden, "a non-admin reading the job queue");
    }

    [Fact]
    public async Task AppendingAPriceThroughTheApiKeepsTheMinimumOrderFresh()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // The whole route, not a hand-built equivalent: an operator types a minimum order, a price is appended afterwards,
        // and the field has to still read as stated. The route rebuilds the offer from its stored row, so a source that is
        // not on that row disappears here and nowhere else.
        var created = await _owner.PostAsJsonAsync(
            "/api/catalogue/offers",
            new { supplierId = "supplier-1", sku = "SKU-MIN", title = "منتج الحد الأدنى", saleUnit = "piece", minimumOrder = 12 },
            cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "saving an offer with a minimum order");
        var offer = await created.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);
        Assert.NotNull(offer);

        var before = await _owner.GetFromJsonAsync<CatalogueFreshnessView>($"/api/catalogue/offers/{offer!.Id}/freshness", cancellationToken);
        var stated = Assert.Single(before!.Fields, row => row.Field == "minimumOrder");
        Assert.NotNull(stated.ObservedAt);

        var appended = await _owner.PostAsJsonAsync(
            $"/api/catalogue/offers/{offer.Id}/prices",
            new { tiers = new[] { new { kind = "Unit", amount = 13m, currency = "EGP" } } },
            cancellationToken);
        await ExpectAsync(appended, HttpStatusCode.OK, "appending a price");

        var after = await _owner.GetFromJsonAsync<CatalogueFreshnessView>($"/api/catalogue/offers/{offer.Id}/freshness", cancellationToken);
        var stillStated = Assert.Single(after!.Fields, row => row.Field == "minimumOrder");
        Assert.NotNull(stillStated.ObservedAt);
    }

    [Fact]
    public async Task AnOfferWithoutAMinimumOrderReadsUnknownForIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var created = await _owner.PostAsJsonAsync(
            "/api/catalogue/offers",
            new { supplierId = "supplier-1", sku = "SKU-NOMIN", title = "منتج من غير حد أدنى", saleUnit = "piece" },
            cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "saving an offer with no minimum order");
        var offer = await created.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);

        var view = await _owner.GetFromJsonAsync<CatalogueFreshnessView>($"/api/catalogue/offers/{offer!.Id}/freshness", cancellationToken);
        var minimum = Assert.Single(view!.Fields, row => row.Field == "minimumOrder");
        Assert.Null(minimum.ObservedAt);
    }

    [Fact]
    public async Task AnOfferIsNotVisibleToAnotherAccount()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var created = await _owner.PostAsJsonAsync("/api/catalogue/offers", new { supplierId = "supplier-1", sku = "SKU-SECRET", title = "منتج سرّي" }, cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "saving an offer");
        var offer = await created.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);

        // 404 rather than 403: a wrong id must not confirm that the offer exists.
        var fetched = await _second.GetAsync($"/api/catalogue/offers/{offer!.Id}", cancellationToken);
        await ExpectAsync(fetched, HttpStatusCode.NotFound, "another account reading that offer");

        var listed = await _second.GetFromJsonAsync<List<CatalogueOfferRow>>("/api/catalogue/offers", cancellationToken);
        Assert.DoesNotContain(listed!, row => row.Id == offer.Id);
    }

    [Fact]
    public async Task AManualOfferIsRefusedWithoutAProductNameAndFoundByOneWhenItHasIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // A product always has a name: a write with none is refused rather than stored nameless and lost from every filter.
        var refused = await _owner.PostAsJsonAsync(
            "/api/catalogue/offers",
            new { supplierId = "supplier-1", sku = "SKU-NAME" },
            cancellationToken);
        await ExpectAsync(refused, HttpStatusCode.BadRequest, "an offer with no product name");

        var created = await _owner.PostAsJsonAsync(
            "/api/catalogue/offers",
            new { supplierId = "supplier-1", sku = "SKU-NAME", title = "شامبو جوز الهند" },
            cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "an offer with a product name");

        // The same name from a second supplier: another product, and both are found by the name.
        var second = await _owner.PostAsJsonAsync(
            "/api/catalogue/offers",
            new { supplierId = "supplier-2", sku = "SKU-NAME-2", title = "شامبو جوز الهند" },
            cancellationToken);
        await ExpectAsync(second, HttpStatusCode.OK, "the same name from another supplier");

        // The hole this closes: the manual route used to write the offer with no product, so a name filter could not see it.
        var byName = await _owner.GetFromJsonAsync<ResultsView>(
            "/api/catalogue/results?name=" + Uri.EscapeDataString("شامبو جوز الهند"),
            cancellationToken);
        Assert.NotNull(byName);
        Assert.Contains(byName!.Rows, row => row.Sku == "SKU-NAME");
        Assert.Contains(byName.Rows, row => row.Sku == "SKU-NAME-2");

        // Two suppliers, two products, each offer under its own: the same name never merges them.
        var suppliers = byName.Rows.Where(row => row.Sku is "SKU-NAME" or "SKU-NAME-2").Select(row => row.SupplierId).Distinct().ToList();
        Assert.Equal(2, suppliers.Count);
        Assert.Equal(0, byName.Unlinked);
    }

    [Fact]
    public async Task AComparisonOverHttpIsThePickedRowsAndNeverAnotherAccounts()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // Saved through the routes the app uses, then compared through the route the screen calls.
        var firstSaved = await _owner.PostAsJsonAsync(
            "/api/catalogue/offers",
            new { supplierId = "supplier-1", sku = "SKU-CMP-1", title = "منتج للمقارنة", saleUnit = "carton" },
            cancellationToken);
        await ExpectAsync(firstSaved, HttpStatusCode.OK, "saving the first compared offer");
        var first = await firstSaved.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);

        var secondSaved = await _owner.PostAsJsonAsync(
            "/api/catalogue/offers",
            new { supplierId = "supplier-2", sku = "SKU-CMP-2", title = "منتج للمقارنة", saleUnit = "piece" },
            cancellationToken);
        await ExpectAsync(secondSaved, HttpStatusCode.OK, "saving the second compared offer");
        var second = await secondSaved.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);

        var otherSaved = await _second.PostAsJsonAsync(
            "/api/catalogue/offers",
            new { supplierId = "supplier-1", sku = "SKU-CMP-3", title = "منتج تاني للمقارنة" },
            cancellationToken);
        await ExpectAsync(otherSaved, HttpStatusCode.OK, "the second account saving an offer");
        var theirs = await otherSaved.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);

        var answer = await _owner.GetFromJsonAsync<CompareView>(
            $"/api/catalogue/compare?ids={first!.Id},{second!.Id}",
            cancellationToken);
        Assert.NotNull(answer);
        Assert.Equal(2, answer!.Requested);
        Assert.Equal(2, answer.Found);
        Assert.Empty(answer.Missing);
        Assert.Equal(new[] { first.Id, second.Id }, answer.Rows.Select(row => row.OfferId));

        // The unit and the reading travel with each column: two prices in different units must not read as comparable.
        Assert.Equal("carton", answer.Rows[0].Unit);
        Assert.Equal("piece", answer.Rows[1].Unit);
        Assert.All(answer.Rows, row => Assert.False(string.IsNullOrWhiteSpace(row.SupplierId)));

        // The other account's row, asked for by id: not found, and the answer does not say whether it exists at all.
        var mixed = await _owner.GetFromJsonAsync<CompareView>(
            $"/api/catalogue/compare?ids={first.Id},{theirs!.Id}",
            cancellationToken);
        Assert.Equal(1, mixed!.Found);
        Assert.Equal(new[] { theirs.Id }, mixed.Missing);
        Assert.Equal(new[] { first.Id }, mixed.Rows.Select(row => row.OfferId));

        // One id is not a comparison; five is more than the screen can read.
        var single = await _owner.GetAsync($"/api/catalogue/compare?ids={first.Id}", cancellationToken);
        await ExpectAsync(single, HttpStatusCode.BadRequest, "a comparison of one row");

        var tooMany = await _owner.GetAsync("/api/catalogue/compare?ids=a,b,c,d,e", cancellationToken);
        await ExpectAsync(tooMany, HttpStatusCode.BadRequest, "a comparison of five rows");

        // And nobody signed in at all gets nothing.
        var anonymous = _factory!.CreateClient();
        anonymous.DefaultRequestHeaders.Add(ClientHeader, ClientValue);
        var refused = await anonymous.GetAsync($"/api/catalogue/compare?ids={first.Id},{second.Id}", cancellationToken);
        await ExpectAsync(refused, HttpStatusCode.Unauthorized, "a comparison nobody signed in for");
    }

    [Fact]
    public async Task ASuppliersContactsAreTheNewestReadingAndTheTwoEmptiesAreDifferentAnswers()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await NewSupplierAsync("contactable");

        // Never read is its own answer, not an empty list: it is a reason to go read, not a dead end.
        var never = await _owner.GetFromJsonAsync<ContactView>($"/api/suppliers/{id}/contacts", cancellationToken);
        Assert.NotNull(never);
        Assert.Equal("never-read", never!.State);
        Assert.Empty(never.Contacts);
        Assert.Null(never.ReadAt);

        // The reading a build would have produced, stored through the store the build writes with.
        var store = _factory!.Services.GetRequiredService<SanfBox.Application.Suppliers.ISupplierContactStore>();
        await store.SaveReadingAsync(
            id,
            [
                new SanfBox.Domain.Channels.SupplierContact(SanfBox.Domain.Channels.ContactKind.Phone, "01278706667"),
                new SanfBox.Domain.Channels.SupplierContact(SanfBox.Domain.Channels.ContactKind.Username, "@kidsworldstore"),
            ],
            DateTimeOffset.UtcNow,
            "https://t.me/contactable",
            cancellationToken);

        var read = await _owner.GetFromJsonAsync<ContactView>($"/api/suppliers/{id}/contacts", cancellationToken);
        Assert.NotNull(read);
        Assert.Equal("read", read!.State);
        Assert.NotNull(read.ReadAt);
        Assert.Equal("https://t.me/contactable", read.Source);

        // A phone becomes a wa.me link with the trunk zero turned into the country code. A username opens nothing, because this
        // product cannot open one and a made-up link would be worse than no link.
        var phone = Assert.Single(read.Contacts, contact => contact.Kind == "Phone");
        Assert.Equal("https://wa.me/201278706667", phone.Link);
        var username = Assert.Single(read.Contacts, contact => contact.Kind == "Username");
        Assert.Null(username.Link);

        // A supplier nobody has heard of is 404, and nobody signed in gets nothing.
        var unknown = await _owner.GetAsync("/api/suppliers/supplier-that-does-not-exist/contacts", cancellationToken);
        await ExpectAsync(unknown, HttpStatusCode.NotFound, "the contacts of an unknown supplier");

        var anonymous = _factory!.CreateClient();
        anonymous.DefaultRequestHeaders.Add(ClientHeader, ClientValue);
        var refused = await anonymous.GetAsync($"/api/suppliers/{id}/contacts", cancellationToken);
        await ExpectAsync(refused, HttpStatusCode.Unauthorized, "contacts nobody signed in for");
    }

    [Fact]
    public async Task AComposedMessageIsTheContactsOwnLinkWithTheWordsTheScreenTyped()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await NewSupplierAsync("composable");

        var store = _factory!.Services.GetRequiredService<SanfBox.Application.Suppliers.ISupplierContactStore>();
        await store.SaveReadingAsync(
            id,
            [
                new SanfBox.Domain.Channels.SupplierContact(SanfBox.Domain.Channels.ContactKind.Phone, "01278706667"),
                new SanfBox.Domain.Channels.SupplierContact(SanfBox.Domain.Channels.ContactKind.Email, "orders@sample-supplier.example"),
                new SanfBox.Domain.Channels.SupplierContact(SanfBox.Domain.Channels.ContactKind.Username, "@kidsworldstore"),
            ],
            DateTimeOffset.UtcNow,
            "https://sample-supplier.example/contact",
            cancellationToken);

        // No words, no compose link: the plain link is already there for typing in the chat itself.
        var plain = await _owner.GetFromJsonAsync<ContactView>($"/api/suppliers/{id}/contacts", cancellationToken);
        Assert.All(plain!.Contacts, contact => Assert.Null(contact.Compose));

        // The words are the person's own, and they survive the link: a newline, an ampersand and a question mark in a message
        // are encoded rather than ending the link early. The trunk zero is still turned into the country code, because the
        // compose link is built from the same rule the plain one is.
        var words = "عايز ٤ كراتين\nالسعر كام & التسليم إمتى؟";
        var typed = Uri.EscapeDataString(words);
        var read = await _owner.GetFromJsonAsync<ContactView>($"/api/suppliers/{id}/contacts?text={typed}", cancellationToken);
        Assert.NotNull(read);

        var phone = Assert.Single(read!.Contacts, contact => contact.Kind == "Phone");
        Assert.Equal($"https://wa.me/201278706667?text={typed}", phone.Compose);
        Assert.Equal("https://wa.me/201278706667", phone.Link);

        var email = Assert.Single(read.Contacts, contact => contact.Kind == "Email");
        Assert.Equal($"mailto:orders@sample-supplier.example?body={typed}", email.Compose);

        // A username opens nothing, so it composes nothing either - a box that opens no chat is worse than no box.
        var username = Assert.Single(read.Contacts, contact => contact.Kind == "Username");
        Assert.Null(username.Compose);
    }

    [Fact]
    public async Task APriceRevisionIsAppendedAndTheNewestIsCurrent()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var created = await _owner.PostAsJsonAsync("/api/catalogue/offers", new { supplierId = "supplier-1", sku = "SKU-PRICE", title = "منتج السعر" }, cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "saving an offer");
        var offer = await created.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);

        var older = await _owner.PostAsJsonAsync(
            $"/api/catalogue/offers/{offer!.Id}/prices",
            new { effectiveAt = "2026-12-01T00:00:00Z", tiers = new[] { new { kind = "Unit", amount = 40m, currency = "EGP" } } },
            cancellationToken);
        await ExpectAsync(older, HttpStatusCode.OK, "saving the older price");

        var newer = await _owner.PostAsJsonAsync(
            $"/api/catalogue/offers/{offer.Id}/prices",
            new { effectiveAt = "2026-12-10T00:00:00Z", tiers = new[] { new { kind = "Unit", amount = 45m, currency = "EGP" } } },
            cancellationToken);
        await ExpectAsync(newer, HttpStatusCode.OK, "saving the newer price");

        var fetched = await _owner.GetFromJsonAsync<CatalogueOfferRow>($"/api/catalogue/offers/{offer.Id}", cancellationToken);
        Assert.Equal(2, fetched!.Revisions!.Count);
        // The newest by effective time is the current one, and the older revision is still there to read.
        var current = fetched.Revisions.OrderByDescending(revision => revision.EffectiveAt).First();
        Assert.Equal(45m, current.Tiers![0].Amount);
        Assert.Contains(fetched.Revisions, revision => revision.Tiers![0].Amount == 40m);
    }

    [Fact]
    public async Task APriceInACurrencyThatIsNotACodeIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var created = await _owner.PostAsJsonAsync("/api/catalogue/offers", new { supplierId = "supplier-1", sku = "SKU-BAD", title = "منتج عملة غلط" }, cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "saving an offer");
        var offer = await created.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);

        var refused = await _owner.PostAsJsonAsync(
            $"/api/catalogue/offers/{offer!.Id}/prices",
            new { tiers = new[] { new { kind = "Unit", amount = 40m, currency = "egp" } } },
            cancellationToken);

        await ExpectAsync(refused, HttpStatusCode.BadRequest, "a price in a currency that is not a code");
    }

    [Fact]
    public async Task ADateThatDoesNotParseIsRefusedRatherThanTreatedAsNow()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var created = await _owner.PostAsJsonAsync("/api/catalogue/offers", new { supplierId = "supplier-1", sku = "SKU-DATE", title = "منتج تاريخ غلط" }, cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "saving an offer");
        var offer = await created.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);

        // An old price with a mangled date must not become today's price by falling back to now.
        var refused = await _owner.PostAsJsonAsync(
            $"/api/catalogue/offers/{offer!.Id}/prices",
            new { effectiveAt = "10/12/2026 whatever", tiers = new[] { new { kind = "Unit", amount = 40m, currency = "EGP" } } },
            cancellationToken);

        await ExpectAsync(refused, HttpStatusCode.BadRequest, "a price whose effective date does not parse");

        var fetched = await _owner.GetFromJsonAsync<CatalogueOfferRow>($"/api/catalogue/offers/{offer.Id}", cancellationToken);
        Assert.Empty(fetched!.Revisions ?? []);
    }

    [Fact]
    public async Task AnOmittedDateMeansNowAndIsAccepted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var created = await _owner.PostAsJsonAsync("/api/catalogue/offers", new { supplierId = "supplier-1", sku = "SKU-NOW", title = "منتج من غير تاريخ" }, cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "saving an offer");
        var offer = await created.Content.ReadFromJsonAsync<CatalogueOfferRow>(cancellationToken);

        var accepted = await _owner.PostAsJsonAsync(
            $"/api/catalogue/offers/{offer!.Id}/prices",
            new { tiers = new[] { new { kind = "Unit", amount = 40m, currency = "EGP" } } },
            cancellationToken);

        await ExpectAsync(accepted, HttpStatusCode.OK, "a price with no date supplied");
    }

    [Fact]
    public async Task ABuildBelongsToTheAccountThatStartedIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (ownerId, secondId) = await AccountIdsAsync(cancellationToken);
        Assert.NotEqual(ownerId, secondId);

        // A real entry in the registry, started for the owner exactly as a build started through the API would be.
        var registry = _factory!.Services.GetRequiredService<SanfBox.Api.BuildProgressRegistry>();
        registry.Start("build-owned", ownerId);

        await ExpectAsync(await _owner.GetAsync("/api/packs/progress/build-owned", cancellationToken), HttpStatusCode.OK, "the owner reading their own build's progress");
        await ExpectAsync(await _second.GetAsync("/api/packs/progress/build-owned", cancellationToken), HttpStatusCode.NotFound, "another account reading that progress");
        await ExpectAsync(await _second.PostAsync("/api/packs/build-owned/cancel", content: null, cancellationToken), HttpStatusCode.NotFound, "another account cancelling that build");
        await ExpectAsync(await _owner.PostAsync("/api/packs/build-owned/cancel", content: null, cancellationToken), HttpStatusCode.OK, "the owner cancelling their own build");

        // This entry was started by hand, so there is no worker to notice the cancellation and finish it. The test
        // closes it the way the worker would, otherwise the fixture sees a build that never ends and is right to say so.
        registry.Finish("build-owned", "البناء اتلغى");
        Assert.Empty(registry.Unfinished());
    }

    [Fact]
    public async Task ACachedPackWhoseSourceWasRevokedIsRefusedToItsOwnerOverHttp()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (ownerId, _) = await AccountIdsAsync(cancellationToken);
        var cache = _factory!.Services.GetRequiredService<SanfBox.Application.Suppliers.IPackCacheStore>();

        // A supplier the directory knows, made visible, then its one source withdrawn - the state a pack built before the
        // withdrawal must not be served in.
        var supplierId = await NewSupplierAsync("revoked_source_shop");
        var added = await _owner.PostAsJsonAsync(
            $"/api/directory/{supplierId}/sources",
            new { kind = "TelegramChannel", value = "@revoked_source_shop", status = "Qualified", reason = "found it" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);

        // The key the row was written under is the route's answer, not a string this test composes: the canonical form is the
        // product's to decide, and a test that guesses it tests its own guess. This is what let the hyphen case sit here
        // looking like a download failure - the guess was a key no row could ever hold.
        var source = await added.Content.ReadFromJsonAsync<SourceRow>(cancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(source!.IdentityKey));

        var shown = await _owner.PostAsJsonAsync(
            $"/api/directory/{supplierId}/visibility",
            new { visibility = "Visible", reason = "listed in the directory" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);

        var revoked = await _owner.PostAsJsonAsync(
            $"/api/directory/{supplierId}/source-status",
            new { identityKey = source.IdentityKey, status = "Revoked", reason = "the supplier withdrew permission" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);

        // The pack the owner built while the source was allowed, served from the cache the way a restart leaves it.
        var files = SanfBox.Infrastructure.Storage.PackFileStore.BesideApp();
        var docxPath = files.Save([1, 2, 3], "docx");
        await cache.SaveAsync(
            new SanfBox.Application.Suppliers.PackCacheEntry(
                "pack-of-the-revoked-source",
                ownerId,
                SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
                "@revoked_source_shop",
                null,
                1,
                0,
                "{}",
                [],
                [],
                DateTimeOffset.UtcNow,
                docxPath,
                null),
            cancellationToken);

        // The owner would have been served this a moment ago. Now the answer is a refusal that says why, not a file.
        await ExpectAsync(
            await _owner.GetAsync("/api/packs/pack-of-the-revoked-source/pack.docx", cancellationToken),
            HttpStatusCode.Conflict,
            "the owner downloading a pack whose source was revoked after it was built");
    }

    [Fact]
    public async Task ACachedPackIsServedToTheAccountThatBuiltItAndToNobodyElse()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (ownerId, secondId) = await AccountIdsAsync(cancellationToken);
        var cache = _factory!.Services.GetRequiredService<SanfBox.Application.Suppliers.IPackCacheStore>();

        // A cached pack is what a restart leaves behind: the in-memory copy is gone and the download reads this row.
        // The bytes go to disk and the row carries the paths, exactly as a real build writes them - a row with empty
        // byte columns and no paths has nothing to serve, which is what the first version of this test got wrong.
        var files = SanfBox.Infrastructure.Storage.PackFileStore.BesideApp();
        var docxPath = files.Save([1, 2, 3], "docx");
        var pdfPath = files.Save([4, 5, 6], "pdf");

        await cache.SaveAsync(
            new SanfBox.Application.Suppliers.PackCacheEntry(
                "pack-of-the-owner",
                ownerId,
                SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
                "@owned_shop",
                null,
                1,
                0,
                "{}",
                [],
                [],
                DateTimeOffset.UtcNow,
                docxPath,
                pdfPath),
            cancellationToken);

        await ExpectAsync(await _owner.GetAsync("/api/packs/pack-of-the-owner/pack.docx", cancellationToken), HttpStatusCode.OK, "the owner downloading their own cached pack");
        await ExpectAsync(await _second.GetAsync("/api/packs/pack-of-the-owner/pack.docx", cancellationToken), HttpStatusCode.NotFound, "another account downloading that pack");
        await ExpectAsync(await _second.GetAsync("/api/packs/pack-of-the-owner/pack.pdf", cancellationToken), HttpStatusCode.NotFound, "another account downloading its PDF");

        // Fail closed: a row written before the owner column existed belongs to nobody, so nobody is served it.
        await cache.SaveAsync(
            new SanfBox.Application.Suppliers.PackCacheEntry(
                "pack-with-no-owner",
                null,
                SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
                "@unowned_shop",
                null,
                1,
                0,
                "{}",
                [],
                [],
                DateTimeOffset.UtcNow,
                files.Save([7, 8, 9], "docx"),
                files.Save([10, 11, 12], "pdf")),
            cancellationToken);

        await ExpectAsync(await _owner.GetAsync("/api/packs/pack-with-no-owner/pack.docx", cancellationToken), HttpStatusCode.NotFound, "the owner downloading a pack with no owner");
        await ExpectAsync(await _second.GetAsync("/api/packs/pack-with-no-owner/pack.docx", cancellationToken), HttpStatusCode.NotFound, "another account downloading a pack with no owner");
    }

    /// <summary>The two accounts as the database holds them, because ownership is compared by account id.</summary>
    private async Task<(string OwnerId, string SecondId)> AccountIdsAsync(CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        await using var context = new SqlServerSanfBoxDbContext(options);

        var owner = await context.Accounts.AsNoTracking().FirstAsync(account => account.Email == OwnerEmail, cancellationToken);
        var second = await context.Accounts.AsNoTracking().FirstAsync(account => account.Email == SecondEmail, cancellationToken);
        return (owner.Id, second.Id);
    }

    [Fact]
    public async Task AHiddenSupplierStopsABuildAndADeniedSourceStopsItToo()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        const string channel = "@blockedshop";

        var supplier = await NewSupplierAsync("blockedshop");
        var added = await _owner.PostAsJsonAsync(
            $"/api/directory/{supplier}/sources",
            new { kind = "TelegramChannel", value = channel, status = "Qualified", reason = "from the shop" },
            cancellationToken);
        await ExpectAsync(added, HttpStatusCode.OK, "adding a source to the directory");
        var source = await added.Content.ReadFromJsonAsync<DirectorySourceRow>(cancellationToken);

        await ExpectAsync(
            await _owner.PostAsJsonAsync($"/api/directory/{supplier}/visibility", new { visibility = "Visible", reason = "goes live" }, cancellationToken),
            HttpStatusCode.OK,
            "showing the supplier");

        await ExpectAsync(
            await _owner.PostAsJsonAsync($"/api/directory/{supplier}/visibility", new { visibility = "Hidden", reason = "pulled" }, cancellationToken),
            HttpStatusCode.OK,
            "hiding the supplier");

        var hidden = await _owner.PostAsJsonAsync("/api/packs", new { channel }, cancellationToken);
        await ExpectAsync(hidden, HttpStatusCode.BadRequest, "a build of a hidden supplier");

        await ExpectAsync(
            await _owner.PostAsJsonAsync($"/api/directory/{supplier}/visibility", new { visibility = "Visible", reason = "back" }, cancellationToken),
            HttpStatusCode.OK,
            "showing it again");

        await ExpectAsync(
            await _owner.PostAsJsonAsync(
                $"/api/directory/{supplier}/source-status",
                new { identityKey = source!.IdentityKey, status = "Denied", reason = "not ours to read" },
                cancellationToken),
            HttpStatusCode.OK,
            "denying the source");

        var denied = await _owner.PostAsJsonAsync("/api/packs", new { channel }, cancellationToken);
        await ExpectAsync(denied, HttpStatusCode.BadRequest, "a build of a denied source");
    }

    [Fact]
    public async Task EveryChannelSpellingTheBuildAcceptsIsRefusedWhenTheSupplierIsHidden()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supplier = await NewSupplierAsync("spelledshop");

        await ExpectAsync(
            await _owner.PostAsJsonAsync(
                $"/api/directory/{supplier}/sources",
                new { kind = "TelegramChannel", value = "@spelledshop", status = "Qualified", reason = "from the shop" },
                cancellationToken),
            HttpStatusCode.OK,
            "adding the channel");

        await ExpectAsync(
            await _owner.PostAsJsonAsync($"/api/directory/{supplier}/visibility", new { visibility = "Hidden", reason = "pulled" }, cancellationToken),
            HttpStatusCode.OK,
            "hiding the supplier");

        // Each of these is a spelling the build itself would read as the same channel, so each has to be refused.
        foreach (var spelling in new[] { "spelledshop", "@spelledshop", "t.me/spelledshop", "https://t.me/s/spelledshop", "WWW.T.ME/spelledshop" })
        {
            var refused = await _owner.PostAsJsonAsync("/api/packs", new { channel = spelling }, cancellationToken);
            await ExpectAsync(refused, HttpStatusCode.BadRequest, $"a build of the hidden channel as '{spelling}'");
        }
    }

    [Fact]
    public async Task AHiddenDeniedOrPausedWebsiteStopsABuildAndAnUnknownOneStillRuns()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supplier = await NewSupplierAsync("blockedstore");

        var added = await _owner.PostAsJsonAsync(
            $"/api/directory/{supplier}/sources",
            new { kind = "Website", value = "https://www.blocked-store.example/", status = "Qualified", reason = "the shop" },
            cancellationToken);
        await ExpectAsync(added, HttpStatusCode.OK, "adding the website");
        var source = await added.Content.ReadFromJsonAsync<DirectorySourceRow>(cancellationToken);

        await ExpectAsync(
            await _owner.PostAsJsonAsync($"/api/directory/{supplier}/visibility", new { visibility = "Hidden", reason = "pulled" }, cancellationToken),
            HttpStatusCode.OK,
            "hiding the supplier");

        // A different spelling of the same address has to reach the same row.
        foreach (var address in new[] { "http://blocked-store.example/products", "https://www.blocked-store.example" })
        {
            var refused = await _owner.PostAsJsonAsync("/api/packs", new { store = address }, cancellationToken);
            await ExpectAsync(refused, HttpStatusCode.BadRequest, $"a build of the hidden website as '{address}'");
        }

        await ExpectAsync(
            await _owner.PostAsJsonAsync($"/api/directory/{supplier}/visibility", new { visibility = "Visible", reason = "back" }, cancellationToken),
            HttpStatusCode.OK,
            "showing it again");

        await ExpectAsync(
            await _owner.PostAsJsonAsync(
                $"/api/directory/{supplier}/source-status",
                new { identityKey = source!.IdentityKey, status = "Denied", reason = "not ours" },
                cancellationToken),
            HttpStatusCode.OK,
            "denying the website");

        var denied = await _owner.PostAsJsonAsync("/api/packs", new { store = "https://blocked-store.example/" }, cancellationToken);
        await ExpectAsync(denied, HttpStatusCode.BadRequest, "a build of the denied website");

        await ExpectAsync(
            await _owner.PostAsJsonAsync(
                $"/api/directory/{supplier}/source-status",
                new { identityKey = source.IdentityKey, status = "Paused", reason = "later" },
                cancellationToken),
            HttpStatusCode.OK,
            "pausing the website");

        var paused = await _owner.PostAsJsonAsync("/api/packs", new { store = "https://blocked-store.example/" }, cancellationToken);
        await ExpectAsync(paused, HttpStatusCode.BadRequest, "a build of the paused website");

        // A website the directory does not know is not refused: the tool worked before the directory existed.
        var unknown = await _owner.PostAsJsonAsync("/api/packs", new { store = "https://unknown-shop.invalid/" }, cancellationToken);
        await ExpectAsync(unknown, HttpStatusCode.Accepted, "a build of a website the directory does not know");
    }

    [Fact]
    public async Task AWebsiteOnANonDefaultPortIsMatchedByTheSamePortAndNotByTheBareHost()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supplier = await NewSupplierAsync("portedstore");

        // Denied from the start: the refusal below has to come from the source rule reached through the ported key,
        // not from a supplier that happens to be hidden. A qualified source is readable, so the first version of this
        // test expected a 400 that could not happen.
        var added = await _owner.PostAsJsonAsync(
            $"/api/directory/{supplier}/sources",
            new { kind = "Website", value = "https://ported-store.example:8443/", status = "Denied", reason = "not ours to read" },
            cancellationToken);
        await ExpectAsync(added, HttpStatusCode.OK, "adding the denied ported website");

        await ExpectAsync(
            await _owner.PostAsJsonAsync($"/api/directory/{supplier}/visibility", new { visibility = "Visible", reason = "goes live" }, cancellationToken),
            HttpStatusCode.OK,
            "showing the supplier");

        // The same address written another way still reaches the row: the port is part of the identity.
        foreach (var address in new[] { "https://ported-store.example:8443/products", "ported-store.example:8443" })
        {
            var refused = await _owner.PostAsJsonAsync("/api/packs", new { store = address }, cancellationToken);
            await ExpectAsync(refused, HttpStatusCode.BadRequest, $"a build of the denied source as '{address}'");
        }

        // The bare host is a different address, so this row does not refuse it.
        var bare = await _owner.PostAsJsonAsync("/api/packs", new { store = "https://ported-store.example/" }, cancellationToken);
        await ExpectAsync(bare, HttpStatusCode.Accepted, "a build of the bare host, which is a different address");

        // And the ported key still finds the row when the supplier is the thing that is closed.
        await ExpectAsync(
            await _owner.PostAsJsonAsync($"/api/directory/{supplier}/visibility", new { visibility = "Hidden", reason = "pulled" }, cancellationToken),
            HttpStatusCode.OK,
            "hiding the supplier");

        var hidden = await _owner.PostAsJsonAsync("/api/packs", new { store = "https://ported-store.example:8443/" }, cancellationToken);
        await ExpectAsync(hidden, HttpStatusCode.BadRequest, "a build of the hidden supplier on its port");
    }

    /// <summary>
    /// Every path that can answer with a row fault carries the word for its field. Three of them exist - an import outcome, a
    /// picture batch and a typed product - and a screen prints what it is given, so one path that forgets the label renders
    /// "undefined" where a word belongs. This drives all three rather than the two that were remembered.
    /// </summary>
    [Fact]
    public async Task EveryFaultPathNamesItsFieldInWords()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supplier = await NewSupplierAsync("labelled");

        // 1. An import outcome: a row with no name.
        using var csv = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("اسم المنتج,السعر\n,55\n")), "file", "nameless.csv" },
            { new StringContent(supplier), "supplierId" },
        };

        var preview = await _owner.PostAsync("/api/imports", csv, cancellationToken);
        await ExpectAsync(preview, HttpStatusCode.OK, "a preview with a refused row");
        var previewBody = await preview.Content.ReadFromJsonAsync<ImportPreviewRow>(cancellationToken);
        var previewFault = Assert.Single(previewBody!.RowFaults ?? []);
        Assert.Equal("الاسم", previewFault.FieldLabel);

        // 2. A typed product: a price that is not a number.
        using var product = new MultipartFormDataContent
        {
            { new StringContent("شامبو"), "title" },
            { new StringContent("مش رقم"), "unitPrice" },
            { new StringContent(supplier), "supplierId" },
        };

        var refused = await _owner.PostAsync("/api/imports/products", product, cancellationToken);
        await ExpectAsync(refused, HttpStatusCode.BadRequest, "a typed product with a price that is not a number");
        var refusedBody = await refused.Content.ReadFromJsonAsync<ManualProductAnswer>(cancellationToken);
        var productFault = Assert.Single(refusedBody!.RowFaults ?? []);
        Assert.Equal("سعر الوحدة", productFault.FieldLabel);

        // 3. A picture batch: a file that is not a picture.
        using var pictures = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("not an image")), "files", "notes.png" },
            { new StringContent(supplier), "supplierId" },
        };

        var batch = await _owner.PostAsync("/api/imports/pictures", pictures, cancellationToken);
        await ExpectAsync(batch, HttpStatusCode.BadRequest, "a batch of one file that is not a picture");
        var batchBody = await batch.Content.ReadFromJsonAsync<ManualProductAnswer>(cancellationToken);
        var batchFault = Assert.Single(batchBody!.RowFaults ?? []);
        Assert.Equal("الصورة", batchFault.FieldLabel);
    }

    private sealed record ManualProductAnswer(string? Error, List<ImportFaultRow>? Faults, List<ImportRowFaultRow>? RowFaults);

    [Fact]
    public async Task AnImportPreviewAnswersWithItsColumnsRowsAndFaults()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supplier = await NewSupplierAsync("imported");
        var csv = "اسم المنتج,السعر\nشامبو,40\n,55\n";

        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "file", "prices.csv" },
            { new StringContent(supplier), "supplierId" },
        };

        var response = await _owner.PostAsync("/api/imports", form, cancellationToken);
        await ExpectAsync(response, HttpStatusCode.OK, "a CSV preview");

        var preview = await response.Content.ReadFromJsonAsync<ImportPreviewRow>(cancellationToken);
        Assert.NotNull(preview);
        Assert.Equal("Csv", preview!.Source);
        var rowFaults = preview.RowFaults ?? [];
        var columns = preview.Columns ?? [];
        Assert.Equal(1, preview.Rows);
        var missingTitle = Assert.Single(rowFaults);
        Assert.Equal("missing-title", missingTitle.Code);
        // The word for the field travels with the fault: the screen prints what it is given, so a path that forgets the label
        // renders "undefined" where a word belongs.
        Assert.Equal("الاسم", missingTitle.FieldLabel);
        Assert.Contains(columns, column => column.Field == "Title");
        Assert.Contains(columns, column => column.Field == "UnitPrice");

        // The same bytes again is the same import, said out loud rather than becoming a second one.
        using var again = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "file", "prices.csv" },
            { new StringContent(supplier), "supplierId" },
        };

        var second = await _owner.PostAsync("/api/imports", again, cancellationToken);
        await ExpectAsync(second, HttpStatusCode.OK, "the same file a second time");
        var repeated = await second.Content.ReadFromJsonAsync<ImportPreviewRow>(cancellationToken);
        Assert.True(repeated!.AlreadyImported);
        Assert.Equal(preview.Id, repeated.Id);
    }

    [Fact]
    public async Task AnotherAccountCannotCommitAnImportItDoesNotOwn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supplier = await NewSupplierAsync("owned-import");

        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("name,sku,price\nشامبو,SKU-1,40\n")), "file", "prices.csv" },
            { new StringContent(supplier), "supplierId" },
        };

        var preview = await _owner.PostAsync("/api/imports", form, cancellationToken);
        await ExpectAsync(preview, HttpStatusCode.OK, "the owner's preview");
        var row = await preview.Content.ReadFromJsonAsync<ImportPreviewRow>(cancellationToken);
        Assert.NotNull(row?.Id);

        await ExpectAsync(
            await _second.PostAsync($"/api/imports/{row!.Id}/commit", content: null, cancellationToken),
            HttpStatusCode.NotFound,
            "another account committing that import");

        await ExpectAsync(
            await _owner.PostAsync($"/api/imports/{row.Id}/commit", content: null, cancellationToken),
            HttpStatusCode.OK,
            "the owner committing their own import");

        var listed = await _second.GetFromJsonAsync<List<ImportListRow>>("/api/imports", cancellationToken);
        Assert.NotNull(listed);
        Assert.DoesNotContain(listed!, entry => entry.Id == row.Id);
    }

    [Fact]
    public async Task AManualProductNeedsASupplierAndIsWrittenWithOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supplier = await NewSupplierAsync("manual-entry");

        using var withoutSupplier = new MultipartFormDataContent
        {
            { new StringContent("شامبو"), "title" },
            { new StringContent("40"), "unitPrice" },
            { new StringContent("EGP"), "currency" },
        };

        await ExpectAsync(
            await _owner.PostAsync("/api/imports/products", withoutSupplier, cancellationToken),
            HttpStatusCode.BadRequest,
            "manual entry with no supplier");

        using var withSupplier = new MultipartFormDataContent
        {
            { new StringContent("شامبو"), "title" },
            { new StringContent("SKU-9"), "sku" },
            { new StringContent("عناية"), "category" },
            { new StringContent("40"), "unitPrice" },
            { new StringContent("EGP"), "currency" },
            { new StringContent(supplier), "supplierId" },
        };

        var created = await _owner.PostAsync("/api/imports/products", withSupplier, cancellationToken);
        await ExpectAsync(created, HttpStatusCode.OK, "manual entry with a supplier");
        var body = await created.Content.ReadFromJsonAsync<ManualProductRow>(cancellationToken);
        Assert.NotNull(body?.OfferId);
    }

    [Fact]
    public async Task AnUploadThatDeclaresMoreThanTheCapIsRefusedWithoutBeingRead()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var supplier = await NewSupplierAsync("too-big");

        // The app is running with the small ceiling this fixture configured, so the refusal under test is the real one.
        Assert.Equal(UploadCap, SanfBox.Api.ImportUpload.Cap);

        // A real body over that ceiling: the route answers 413 from the declared length, before reading it.
        var oversize = new string('x', (int)UploadCap + 512);
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(oversize)), "file", "prices.csv" },
            { new StringContent(supplier), "supplierId" },
        };

        await ExpectAsync(
            await _owner.PostAsync("/api/imports", form, cancellationToken),
            HttpStatusCode.RequestEntityTooLarge,
            "an upload that declares more than the cap");
    }

    private async Task<string> NewSupplierAsync(string title)
    {
        var created = await _owner.PostAsJsonAsync(
            "/api/suppliers",
            // The title is a display name and may hold a hyphen; the value has to be a handle the product accepts, because a
            // handle it would have to change is refused now rather than quietly rewritten into a different channel.
            new { kind = "telegram", value = "@" + title.Replace('-', '_'), title, tags = Array.Empty<string>() },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var row = await created.Content.ReadFromJsonAsync<SupplierRow>(TestContext.Current.CancellationToken);
        Assert.NotNull(row);
        return row!.Id;
    }

    /// <summary>A directory source as the add route answers it, including the identity key the row was written under.</summary>
    private sealed record SourceRow(string? Kind, string? Value, string? Status, string? IdentityKey);

    private sealed record ImportPreviewRow(
        string? Id,
        string? Source,
        string? FileName,
        bool AlreadyImported,
        int Rows,
        List<ImportColumnRow>? Columns,
        List<ImportFaultRow>? Faults,
        List<ImportRowFaultRow>? RowFaults);

    private sealed record ImportColumnRow(int Index, string Header, string Field);

    private sealed record ImportFaultRow(string Code, string Detail);

    private sealed record ImportRowFaultRow(int Row, string Field, string? FieldLabel, string Code, string Detail);

    private sealed record ImportListRow(string Id, string Source, string FileName, string State);

    private sealed record ManualProductRow(string? ProductId, string? OfferId);

    private sealed record SettingsView(
        int TableSampleSize,
        bool CountEmptySearches,
        bool LocalOnly,
        bool GeminiEnabled,
        bool CloudflareEnabled,
        int? SupplierCacheHours,
        int SupplierCacheHoursDefault,
        int SupplierCacheHoursInForce,
        CacheHoursRange CacheHoursRange);

    private sealed record CacheHoursRange(int Min, int Max);

    private sealed record SupplierRow(string Id);

    private sealed record DirectorySourceRow(string Kind, string Value, string Status, string IdentityKey);

    private sealed record CatalogueOfferRow(
        string Id,
        string? Sku,
        string? Stock,
        int? StockQuantity,
        List<CatalogueRevisionRow>? Revisions);
    private sealed record CatalogueRevisionRow(DateTimeOffset EffectiveAt, List<CatalogueTierRow>? Tiers);

    private sealed record CatalogueTierRow(string Kind, decimal Amount, string? Currency);

    private sealed record DirectoryRow(string Id);

    private sealed record AuditRow(string Actor, string? Reason);

    [Fact]
    public async Task APackageDraftWithNoUsableFormatIsRefusedAndNothingIsStored()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var before = await _owner.GetFromJsonAsync<List<DraftView>>("/api/packages/drafts", cancellationToken);

        var refused = await _owner.PostAsJsonAsync(
            "/api/packages/drafts",
            new { formats = new[] { "zip", "  " } },
            cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var after = await _owner.GetFromJsonAsync<List<DraftView>>("/api/packages/drafts", cancellationToken);
        Assert.Equal(before!.Count, after!.Count);
    }

    [Fact]
    public async Task APackageDraftWithARowCeilingOfZeroIsRefused()
    {
        var refused = await _owner.PostAsJsonAsync(
            "/api/packages/drafts",
            new { formats = new[] { "pdf" }, rowCap = 0 },
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
    }

    [Fact]
    public async Task APackageDraftKeepsTheProductsOrderWhateverOrderItWasAskedFor()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var made = await _owner.PostAsJsonAsync(
            "/api/packages/drafts",
            new { formats = new[] { "XLSX", "pdf", "pdf" }, rowCap = 500 },
            cancellationToken);

        Assert.Equal(HttpStatusCode.OK, made.StatusCode);
        var draft = await made.Content.ReadFromJsonAsync<DraftView>(cancellationToken);
        Assert.Equal(new[] { "pdf", "xlsx" }, draft!.Formats);
        Assert.Equal(500, draft.RowCap);
        Assert.Equal(1, draft.Version);
    }

    [Fact]
    public async Task AnotherAdminsDraftIsNotFoundAndNotInTheirList()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var made = await _owner.PostAsJsonAsync(
            "/api/packages/drafts",
            new { supplierId = "supplier-one-account", formats = new[] { "pdf" } },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, made.StatusCode);
        var draft = await made.Content.ReadFromJsonAsync<DraftView>(cancellationToken);

        var reached = await _otherAdmin.GetAsync($"/api/packages/drafts/{draft!.Id}", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, reached.StatusCode);

        var theirList = await _otherAdmin.GetFromJsonAsync<List<DraftView>>("/api/packages/drafts", cancellationToken);
        Assert.DoesNotContain(theirList!, row => row.Id == draft.Id);

        var mine = await _owner.GetFromJsonAsync<List<DraftView>>("/api/packages/drafts", cancellationToken);
        Assert.Contains(mine!, row => row.Id == draft.Id);
    }
}

/// <summary>
/// The freshness route's answer as it is actually shaped: one offer and its fields, not a bare list. Deserialising it as a
/// list throws on the object root before any assertion runs, which is how the first version of these tests failed.
/// </summary>
internal sealed record CatalogueFreshnessView(string Offer, IReadOnlyList<CatalogueFreshnessRow> Fields);

/// <summary>One field's freshness as the catalogue route returns it.</summary>
internal sealed record CatalogueFreshnessRow(string Field, string State, DateTimeOffset? ObservedAt, DateTimeOffset LastCheckedAt);

/// <summary>The job queue's answer as the admin screen reads it.</summary>
internal sealed record JobsView(int Count, IReadOnlyList<JobView> Jobs);

/// <summary>One job as the queue route returns it.</summary>
internal sealed record JobView(
    string Id,
    string Kind,
    string Source,
    string Status,
    string? LeaseOwner,
    DateTimeOffset? LeaseExpiresAt,
    int Attempts,
    string? Progress,
    string? LastError);

/// <summary>
/// The comparison's answer as the results screen reads it: how many were asked for, how many came back, which ids did not,
/// and one row per column. Missing is a field of its own because a picked row that is not there has to be accounted for on
/// the screen rather than quietly dropped.
/// </summary>
internal sealed record CompareView(int Requested, int Found, string[] Missing, IReadOnlyList<CompareRow> Rows);

/// <summary>One column of a comparison, carrying the same evidence the results row does.</summary>
internal sealed record CompareRow(
    string OfferId,
    string SupplierId,
    string? Title,
    string? Sku,
    string? Unit,
    decimal? Price,
    string? Currency,
    string? Stock,
    DateTimeOffset? ReadAt,
    string? Source);

/// <summary>A supplier's contacts as the screen reads them: which reading this is, when it was taken and where, and one row per
/// contact with the link the route built from the stored value.</summary>
internal sealed record ContactView(
    string SupplierId,
    string State,
    DateTimeOffset? ReadAt,
    string? Source,
    IReadOnlyList<ContactRow> Contacts);

internal sealed record ContactRow(string Kind, string Value, string? Link, string? Compose);

/// <summary>The results answer as the screen reads it, including how many offers carry no product at all.</summary>
internal sealed record ResultsView(int Cap, bool More, int Unlinked, IReadOnlyList<ResultRowView> Rows);

internal sealed record ResultRowView(string OfferId, string SupplierId, string? Title, string? Sku, string? Unit, decimal? Price, DateTimeOffset? ReadAt, string? Source);

/// <summary>A package draft as the screen reads it back: the intention, the version it is at, and nothing about rows or prices.</summary>
internal sealed record DraftView(string Id, string? SupplierId, string[] Formats, int? RowCap, int Version);
