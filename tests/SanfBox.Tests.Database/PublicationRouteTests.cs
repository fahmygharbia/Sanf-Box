using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Application.Publishing;
using SanfBox.Domain.Publishing;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The publishing routes over HTTP: a draft is published, the link answers with no account at all, withdrawing it kills it at once,
/// and a link whose window has closed answers the same as a withdrawn one. The leak assertion runs over the body the public route
/// actually returns, which is the only place it can be checked for real.
/// </summary>
[Collection("live-database")]
public sealed class PublicationRouteTests : IAsyncLifetime
{
    private const string OwnerEmail = "owner@example.com";
    private const string OwnerPassword = "owner-password-1";
    private const string ClientHeader = "X-Sanf-Client";
    private const string ClientValue = "web";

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
        _owner.DefaultRequestHeaders.Add(ClientHeader, ClientValue);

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

    private async Task<string> DraftAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var draft = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf" } }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        return (await draft.Content.ReadFromJsonAsync<DraftView>(cancellationToken))!.Id;
    }

    private async Task<PublishedAnswer> PublishAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await DraftAsync();

        // Publishing refuses without an approved price, so every published package here carries one, the way the operator's does.
        var priced = await _owner.PostAsJsonAsync($"/api/packages/drafts/{id}/price", new { amount = 4200m, currency = "EGP" }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, priced.StatusCode);

        var published = await _owner.PostAsync($"/api/packages/drafts/{id}/publish", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var answer = await published.Content.ReadFromJsonAsync<PublishedAnswer>(cancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(answer!.Token));
        return answer!;
    }

    private static HttpRequestMessage WithCode(string url, string? code)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (code is not null)
        {
            request.Headers.Add("X-Sanf-Code", code);
        }

        return request;
    }

    /// <summary>
    /// The acceptance line's "supplier with direct XLSX only": a supplier that has no channel and no store address, whose whole catalogue
    /// arrives as a file the operator handed over, published as a package. The file here is a CSV rather than a workbook - the XLSX reader
    /// has its own test in the documents project, and this is about the path from an imported file to a published package, which is the
    /// same path either way.
    /// </summary>
    [Fact]
    public async Task APackageForASupplierWhoseOnlyInputIsAFileCarriesTheRowsThatFileImported()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var created = await _owner.PostAsJsonAsync(
            "/api/suppliers",
            new { kind = "website", value = "https://file-only.example", title = "مورد ملف فقط", tags = Array.Empty<string>() },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var supplierId = (await created.Content.ReadFromJsonAsync<SupplierRow>(cancellationToken))!.Id;

        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("اسم المنتج,السعر\nشامبو الملف,40\n")), "file", "prices.csv" },
            { new StringContent(supplierId), "supplierId" },
        };
        var preview = await _owner.PostAsync("/api/imports", form, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var run = await preview.Content.ReadFromJsonAsync<ImportRunAnswer>(cancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(run?.Id));

        var committed = await _owner.PostAsync($"/api/imports/{run!.Id}/commit", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, committed.StatusCode);

        // A draft scoped to that supplier, priced the way the operator prices one, then published.
        var draft = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf" }, supplierId }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var draftId = (await draft.Content.ReadFromJsonAsync<DraftView>(cancellationToken))!.Id;

        Assert.Equal(
            HttpStatusCode.OK,
            (await _owner.PostAsJsonAsync($"/api/packages/drafts/{draftId}/price", new { amount = 1500m, currency = "EGP" }, cancellationToken)).StatusCode);

        var published = await _owner.PostAsync($"/api/packages/drafts/{draftId}/publish", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var answer = await published.Content.ReadFromJsonAsync<PublishedAnswer>(cancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(answer!.Token));

        // The package the merchant opens carries the row the file brought in, read from the public route rather than from the store.
        using var page = await _owner.SendAsync(WithCode($"/api/published/{answer.Token}", answer.Code), cancellationToken);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);

        // Read as a value, not as text: the serializer escapes non-ASCII into \uXXXX, which is correct JSON and decodes fine for the
        // merchant, so a substring search for Arabic in the raw body finds nothing however right the payload is. The consolidated
        // archive's isolation test was fixed for this same reason.
        var payload = await page.Content.ReadFromJsonAsync<PublishedPageAnswer>(cancellationToken);
        Assert.NotNull(payload);

        var offers = await _owner.GetStringAsync($"/api/catalogue/offers?supplierId={Uri.EscapeDataString(supplierId)}", cancellationToken);
        Diagnostics.Line($"publish rows: {string.Join(" | ", payload!.Rows.Select(row => row.Name))}");
        Diagnostics.Line($"publish offers: {offers}");
        Assert.Contains(payload.Rows, row => string.Equals(row.Name, "شامبو الملف", StringComparison.Ordinal));
    }

    /// <summary>
    /// The clause SP-013 could not claim: a hidden supplier does not block new exposure. Hiding is enforced where a pack is built,
    /// and this is the other half - where a package is exposed. A draft that names a hidden supplier is refused with a sentence; a
    /// draft that names no supplier is built from the same query the console reads, so the hidden supplier's rows are not in it. The
    /// supplier is shown and hidden again inside the test, so neither answer can come from an empty catalogue.
    /// </summary>
    [Fact]
    public async Task AHiddenSupplierIsRefusedAPublishAndItsRowsAreOutOfTheSearchThePackageIsBuiltFrom()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var created = await _owner.PostAsJsonAsync(
            "/api/suppliers",
            new { kind = "website", value = "https://hidden-shop.example", title = "مورد مقفول", tags = Array.Empty<string>() },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var supplierId = (await created.Content.ReadFromJsonAsync<SupplierRow>(cancellationToken))!.Id;

        // A row of its own, arrived the way the operator's do: a file the supplier handed over.
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes("اسم المنتج,السعر\nصابون مقفول,25\n")), "file", "prices.csv" },
            { new StringContent(supplierId), "supplierId" },
        };
        var preview = await _owner.PostAsync("/api/imports", form, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var run = await preview.Content.ReadFromJsonAsync<ImportRunAnswer>(cancellationToken);
        Assert.Equal(
            HttpStatusCode.OK,
            (await _owner.PostAsync($"/api/imports/{run!.Id}/commit", content: null, cancellationToken)).StatusCode);

        // Nothing is hidden yet, so the row is in the search: what the refusals below prove is the hiding, not an empty catalogue.
        Assert.Single((await SearchAsync(supplierId, cancellationToken)).Rows);

        await HideAsync(supplierId, "Hidden", cancellationToken);

        var whileHidden = await SearchAsync(supplierId, cancellationToken);
        Assert.Empty(whileHidden.Rows);

        // A draft that names the supplier is refused with a sentence rather than published short.
        var named = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf" }, supplierId }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, named.StatusCode);
        var namedId = (await named.Content.ReadFromJsonAsync<DraftView>(cancellationToken))!.Id;
        Assert.Equal(
            HttpStatusCode.OK,
            (await _owner.PostAsJsonAsync($"/api/packages/drafts/{namedId}/price", new { amount = 1500m, currency = "EGP" }, cancellationToken)).StatusCode);

        var refused = await _owner.PostAsync($"/api/packages/drafts/{namedId}/publish", content: null, cancellationToken);
        var refusedBody = await refused.Content.ReadAsStringAsync(cancellationToken);
        Diagnostics.Line($"publish of a hidden supplier: {(int)refused.StatusCode} {refusedBody}");
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        // A draft that names no supplier is built from the same query, so that row is not in the package either.
        var everything = await DraftAsync();
        Assert.Equal(
            HttpStatusCode.OK,
            (await _owner.PostAsJsonAsync($"/api/packages/drafts/{everything}/price", new { amount = 4200m, currency = "EGP" }, cancellationToken)).StatusCode);
        var published = await _owner.PostAsync($"/api/packages/drafts/{everything}/publish", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        var answer = await published.Content.ReadFromJsonAsync<PublishedAnswer>(cancellationToken);

        using (var page = await _owner.SendAsync(WithCode($"/api/published/{answer!.Token}", answer.Code), cancellationToken))
        {
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            var payload = await page.Content.ReadFromJsonAsync<PublishedPageAnswer>(cancellationToken);
            Diagnostics.Line($"package rows while hidden: {string.Join(" | ", payload!.Rows.Select(row => row.Name))}");
            Assert.DoesNotContain(payload.Rows, row => string.Equals(row.Name, "صابون مقفول", StringComparison.Ordinal));
        }

        // Shown again, the same supplier is back in the search and a package for it carries its row: the refusal was the hiding.
        await HideAsync(supplierId, "Visible", cancellationToken);
        Assert.Single((await SearchAsync(supplierId, cancellationToken)).Rows);

        var again = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf" }, supplierId }, cancellationToken);
        var againId = (await again.Content.ReadFromJsonAsync<DraftView>(cancellationToken))!.Id;
        Assert.Equal(
            HttpStatusCode.OK,
            (await _owner.PostAsJsonAsync($"/api/packages/drafts/{againId}/price", new { amount = 1500m, currency = "EGP" }, cancellationToken)).StatusCode);
        var shown = await _owner.PostAsync($"/api/packages/drafts/{againId}/publish", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, shown.StatusCode);
    }

    /// <summary>
    /// The results the console reads for one supplier: `/api/catalogue/results`, which is the route `core/results.ts` calls and the
    /// one that applies the visibility rule. It is not `/api/catalogue/offers` - that route answers the account's raw list, which the
    /// import's duplicate check reads through the same store method, so it is deliberately unfiltered and would prove nothing here.
    /// </summary>
    private async Task<OfferSearchAnswer> SearchAsync(string supplierId, CancellationToken cancellationToken)
    {
        var body = await _owner.GetStringAsync($"/api/catalogue/results?supplier={Uri.EscapeDataString(supplierId)}", cancellationToken);
        Diagnostics.Line($"search for {supplierId}: {body}");
        return System.Text.Json.JsonSerializer.Deserialize<OfferSearchAnswer>(body, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
    }

    /// <summary>Shows or hides a supplier through the admin route, which is the only way the product records a visibility.</summary>
    private async Task HideAsync(string supplierId, string visibility, CancellationToken cancellationToken)
    {
        var changed = await _owner.PostAsJsonAsync($"/api/directory/{supplierId}/visibility", new { visibility, reason = "test" }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
    }

    [Fact]
    public async Task ALinkAloneOpensNothingAndTheCodeFromTheOtherMessageDoes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var published = await PublishAsync();

        Assert.Equal(8, published.Code.Length);
        using var stranger = _factory!.CreateClient();

        // The link on its own, and a wrong code, answer the same thing: a refusal that does not say whether the publication exists.
        var withoutCode = await stranger.SendAsync(WithCode($"/api/published/{published.Token}", null), cancellationToken);
        var wrongCode = await stranger.SendAsync(WithCode($"/api/published/{published.Token}", "WRONG123"), cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, withoutCode.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, wrongCode.StatusCode);
        Assert.Equal(
            await withoutCode.Content.ReadAsStringAsync(cancellationToken),
            await wrongCode.Content.ReadAsStringAsync(cancellationToken));

        var opened = await stranger.SendAsync(WithCode($"/api/published/{published.Token}", published.Code), cancellationToken);
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);
        var body = await opened.Content.ReadAsStringAsync(cancellationToken);
        Assert.Contains("supplierTitle", body, StringComparison.Ordinal);

        // The offer sheet carries its amount: a published package with no price is not an offer.
        Assert.Contains("\"approvedPrice\":4200", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PublishingWithoutAnApprovedPriceIsRefusedAndSaysWhatToSet()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var id = await DraftAsync();

        var published = await _owner.PostAsync($"/api/packages/drafts/{id}/publish", content: null, cancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, published.StatusCode);
        Assert.Contains("سعر معتمد", await published.Content.ReadAsStringAsync(cancellationToken), StringComparison.Ordinal);

        // Nothing was published, and the same draft publishes once a price is approved.
        var priced = await _owner.PostAsJsonAsync($"/api/packages/drafts/{id}/price", new { amount = 1200m, currency = "EGP" }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, priced.StatusCode);
        Assert.Contains("\"hasApprovedPrice\":true", await priced.Content.ReadAsStringAsync(cancellationToken), StringComparison.Ordinal);

        var now = await _owner.PostAsync($"/api/packages/drafts/{id}/publish", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, now.StatusCode);
    }

    [Fact]
    public async Task ARegeneratedCodeKillsTheOldOneAndTheWithdrawalStillWins()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var published = await PublishAsync();
        using var stranger = _factory!.CreateClient();

        var regenerated = await _owner.PostAsync($"/api/publications/{published.Token}/code", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, regenerated.StatusCode);
        var replacement = await regenerated.Content.ReadFromJsonAsync<CodeAnswer>(cancellationToken);
        Assert.NotEqual(published.Code, replacement!.Code);

        var old = await stranger.SendAsync(WithCode($"/api/published/{published.Token}", published.Code), cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, old.StatusCode);

        var current = await stranger.SendAsync(WithCode($"/api/published/{published.Token}", replacement.Code), cancellationToken);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);

        var withdrawn = await _owner.PostAsync($"/api/publications/{published.Token}/unpublish", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);

        // A correct code does not resurrect a withdrawn link.
        var after = await stranger.SendAsync(WithCode($"/api/published/{published.Token}", replacement.Code), cancellationToken);
        Assert.Equal(HttpStatusCode.Gone, after.StatusCode);
    }

    [Fact]
    public async Task APublishedLinkOpensWithNoAccountAndDiesTheMomentItIsWithdrawn()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var published = await PublishAsync();
        var token = published.Token;

        using var stranger = _factory!.CreateClient();
        var opened = await stranger.SendAsync(WithCode($"/api/published/{token}", published.Code), cancellationToken);
        Assert.Equal(HttpStatusCode.OK, opened.StatusCode);

        var body = await opened.Content.ReadAsStringAsync(cancellationToken);
        Assert.Contains("supplierTitle", body, StringComparison.Ordinal);
        Assert.DoesNotContain("t.me", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sourceReference", body, StringComparison.OrdinalIgnoreCase);

        var withdrawn = await _owner.PostAsync($"/api/publications/{token}/unpublish", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, withdrawn.StatusCode);

        var afterWithdrawal = await stranger.SendAsync(WithCode($"/api/published/{token}", published.Code), cancellationToken);
        Assert.Equal(HttpStatusCode.Gone, afterWithdrawal.StatusCode);
    }

    [Fact]
    public async Task ALinkWhoseWindowHasClosedAnswersAsGone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var store = _factory!.Services.GetRequiredService<IPublicationStore>();
        var closed = Publication
            .Publish("token-closed", "account-1", "draft-1", version: 1, DateTimeOffset.UtcNow.AddDays(-30))
            .WithCode("CODE2345", DateTimeOffset.UtcNow.AddDays(-30));

        await store.SaveAsync(closed, "{\"supplierTitle\":\"مورد\",\"rows\":[]}", cancellationToken);

        using var stranger = _factory.CreateClient();
        var answer = await stranger.SendAsync(WithCode("/api/published/token-closed", "CODE2345"), cancellationToken);

        Assert.Equal(HttpStatusCode.Gone, answer.StatusCode);
    }

    [Fact]
    public async Task ATokenNobodyPublishedAnswersAsNotFound()
    {
        using var stranger = _factory!.CreateClient();

        var answer = await stranger.GetAsync("/api/published/token-never-published", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }
}

/// <summary>A supplier's answer, as far as this file needs it: its id.</summary>
internal sealed record SupplierRow(string Id);

/// <summary>The published page's payload, as far as this file needs it: the rows a merchant sees.</summary>
internal sealed record PublishedPageAnswer(List<PublishedRowAnswer> Rows);

/// <summary>One published row. The name is the product the file carried.</summary>
internal sealed record PublishedRowAnswer(string Name);

/// <summary>The import preview's answer, as far as this file needs it: the run's id.</summary>
internal sealed record ImportRunAnswer(string? Id);

/// <summary>The results page's answer, as far as this file needs it: the rows and the count of unlinked rows beside them.</summary>
internal sealed record OfferSearchAnswer(List<OfferSearchRowAnswer> Rows, int Unlinked);

/// <summary>One result row, as far as this file needs it: which supplier it belongs to.</summary>
internal sealed record OfferSearchRowAnswer(string SupplierId);

/// <summary>The publish route's answer: the link, its version and when it closes.</summary>
internal sealed record PublishedAnswer(string Token, int Version, DateTimeOffset PublishedAt, DateTimeOffset ExpiresAt, string Url, string Code);

/// <summary>The regenerate route's answer: the new code, shown once.</summary>
internal sealed record CodeAnswer(string Token, string Code, DateTimeOffset IssuedAt);
