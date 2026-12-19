using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The pilot order's routes over HTTP: an order is placed and delivers nothing, a payment that is not the price is refused and the
/// order stays pending, the right payment opens a thirty-day window, a refund closes it again and leaves the sale on the record, and
/// nothing here answers a stranger.
/// </summary>
[Collection("live-database")]
public sealed class PilotOrderRouteTests : IAsyncLifetime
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

            // The buyer's page prints where the money goes and who to contact, and a link is not issued while either is unset. The
            // tests set both the way the owner's configuration would, so what they exercise is the delivery rather than the refusal.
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

    private async Task<string> PlaceAsync(decimal amount = 4200m, string currency = "EGP")
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var draft = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf" } }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var draftId = (await draft.Content.ReadFromJsonAsync<DraftAnswer>(cancellationToken))!.Id;

        var placed = await _owner.PostAsJsonAsync("/api/orders", new { draftId, amount, currency }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, placed.StatusCode);
        var order = await placed.Content.ReadFromJsonAsync<OrderAnswer>(cancellationToken);
        return order!.Reference;
    }

    private async Task<OrderAnswer> OrderAsync(string reference)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var answer = await _owner.GetAsync("/api/orders", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        var list = await answer.Content.ReadFromJsonAsync<OrderListAnswer>(cancellationToken);
        var order = list!.Orders.SingleOrDefault(candidate => candidate.Reference == reference);
        Assert.NotNull(order);
        return order!;
    }

    [Fact]
    public async Task APlacedOrderCarriesAReferenceAndDeliversNothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        // The reference is the day it was placed and its place in that day, and nothing else: no amount, no name.
        Assert.Matches(@"^SFB-\d{8}-\d{4}$", reference);

        var order = await OrderAsync(reference);
        Assert.Equal("Pending", order.State);
        Assert.Equal(4200m, order.Amount);
        Assert.Equal("EGP", order.Currency);
        Assert.False(order.CanDownload);
        Assert.Null(order.DownloadExpiresAt);
        Assert.Null(order.Settlement);
    }

    [Fact]
    public async Task APaymentThatIsNotThePriceIsRefusedAndTheOrderStaysPending()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        var wrong = await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "bank-7781", amount = 4000m, verifiedBy = "operator@sanfbox" },
            cancellationToken);

        Assert.Equal(HttpStatusCode.Conflict, wrong.StatusCode);
        var order = await OrderAsync(reference);
        Assert.Equal("Pending", order.State);
        Assert.False(order.CanDownload);
    }

    [Fact]
    public async Task TheRightPaymentOpensThirtyDaysAndASecondConfirmationIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        var paid = await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "bank-7781", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, paid.StatusCode);
        var confirmed = await paid.Content.ReadFromJsonAsync<OrderAnswer>(cancellationToken);

        Assert.Equal("Confirmed", confirmed!.State);
        Assert.True(confirmed.CanDownload);
        Assert.Equal("bank-7781", confirmed.Settlement!.Reference);
        Assert.Equal("operator@sanfbox", confirmed.Settlement.VerifiedBy);
        Assert.Equal(confirmed.ConfirmedAt!.Value.AddDays(30), confirmed.DownloadExpiresAt);

        var again = await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "bank-9999", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task GivingTheMoneyBackClosesTheWindowAndLeavesTheSaleOnTheRecord()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "bank-7781", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);

        var refunded = await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/refund",
            new { amount = 4200m, reason = "buyer changed their mind", by = "operator@sanfbox" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, refunded.StatusCode);

        var order = await OrderAsync(reference);
        Assert.Equal("Refunded", order.State);
        Assert.False(order.CanDownload);
        Assert.Equal(4200m, order.Refund!.Amount);
        Assert.Equal("buyer changed their mind", order.Refund.Reason);
        Assert.Equal("bank-7781", order.Settlement!.Reference);
    }

    [Fact]
    public async Task ARejectedOrderSaysWhyAndCannotBeConfirmedAfterwards()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        var rejected = await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/reject",
            new { reason = "the reference never appeared on a statement" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);

        var order = await OrderAsync(reference);
        Assert.Equal("Rejected", order.State);
        Assert.Equal("the reference never appeared on a statement", order.RejectionReason);

        var late = await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "bank-7781", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
    }

    [Fact]
    public async Task TheBuyersLinkIsIssuedOnceAndOnlyForAPaidOrder()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        // Nothing is delivered for an order nobody paid.
        var tooEarly = await _owner.PostAsync($"/api/orders/{reference}/grant", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);

        await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "bank-7781", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);

        // A link is only handed over for a delivery that can happen: with no built pack in the session, issuing refuses and spends
        // nothing - no token, no file.
        var withoutFile = await _owner.PostAsync($"/api/orders/{reference}/grant", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, withoutFile.StatusCode);

        var store = _factory!.Services.GetRequiredService<SanfBox.Application.Publishing.IPilotOrderStore>();
        var unpaid = await store.FindAsync(reference, cancellationToken);
        await store.SaveAsync(
            unpaid!.AttachFile("package.xlsx", "xlsx", [1, 2, 3], DateTimeOffset.UtcNow),
            cancellationToken);

        var issued = await _owner.PostAsync($"/api/orders/{reference}/grant", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var link = await issued.Content.ReadFromJsonAsync<GrantAnswer>(cancellationToken);
        Assert.StartsWith("/api/orders/download/", link!.DownloadUrl, StringComparison.Ordinal);
        Assert.NotNull(link.ExpiresAt);

        // One link per order: a second one would be a second delivery.
        var again = await _owner.PostAsync($"/api/orders/{reference}/grant", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Fact]
    public async Task TheBuyersLinkServesTheStoredFileOnceAndThenRefuses()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "bank-7781", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);

        // No file yet, so no link exists: issuing refuses rather than handing over a link that delivers nothing. This assertion is
        // what the test was missing - it used to grant first and then expect the download to be gone, which was written before the
        // route learned to refuse. With the grant refused there is no DownloadUrl, the GET went to the app root, and a 200 from the
        // shell read as "the route served without a file". The route was right; the test was describing an older product.
        var withoutFile = await _owner.PostAsync($"/api/orders/{reference}/grant", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.Conflict, withoutFile.StatusCode);

        // The file is written once, by the same writer the console uses, and kept with the order.
        var store = _factory!.Services.GetRequiredService<SanfBox.Application.Publishing.IPilotOrderStore>();
        var order = await store.FindAsync(reference, cancellationToken);
        var bytes = new byte[] { 1, 2, 3, 4, 5 };
        await store.SaveAsync(
            order!.AttachFile("package.xlsx", "xlsx", bytes, DateTimeOffset.UtcNow),
            cancellationToken);

        var issued = await _owner.PostAsync($"/api/orders/{reference}/grant", content: null, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, issued.StatusCode);
        var link = await issued.Content.ReadFromJsonAsync<GrantAnswer>(cancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(link!.DownloadUrl));

        using var stranger = _factory!.CreateClient();
        var first = await stranger.GetAsync(link.DownloadUrl, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(bytes, await first.Content.ReadAsByteArrayAsync(cancellationToken));
        Assert.Equal(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            first.Content.Headers.ContentType?.MediaType);

        // The grant is spent by the first download, and the record says when.
        var second = await stranger.GetAsync(link.DownloadUrl, cancellationToken);
        Assert.Equal(HttpStatusCode.Gone, second.StatusCode);

        var spent = await store.FindAsync(reference, cancellationToken);
        Assert.NotNull(spent!.GrantUsedAt);
    }

    [Fact]
    public async Task TheBuyersPagePrintsTheAmountAndTheTwoValuesTheOwnerSet()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "bank-7781", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);

        var store = _factory!.Services.GetRequiredService<SanfBox.Application.Publishing.IPilotOrderStore>();
        var order = await store.FindAsync(reference, cancellationToken);
        var issued = order!.IssueGrant("buyer-page-token", DateTimeOffset.UtcNow);
        await store.SaveAsync(issued, cancellationToken);

        using var buyer = _factory.CreateClient();
        var page = await buyer.GetAsync("/api/orders/page/buyer-page-token", cancellationToken);

        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var body = await page.Content.ReadAsStringAsync(cancellationToken);
        Assert.Contains("\"amount\":4200", body, StringComparison.Ordinal);
        Assert.Contains("بنك مصر", body, StringComparison.Ordinal);
        Assert.Contains("help@example.com", body, StringComparison.Ordinal);

        // Nothing is ready to download yet: the file is attached when the link is issued through the route, not before.
        Assert.Contains("\"ready\":false", body, StringComparison.Ordinal);

        var unknown = await buyer.GetAsync("/api/orders/page/token-nobody-issued", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task TheOperatorDeliversTheFileAndASecondOneIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        await _owner.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "bank-7781", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);

        // A delivered pack is a document: the extension is checked before anything is kept.
        using var wrongKind = new MultipartFormDataContent();
        var text = new ByteArrayContent("not a pack"u8.ToArray());
        text.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/plain");
        wrongKind.Add(text, "file", "notes.txt");
        var refused = await _owner.PostAsync($"/api/orders/{reference}/file", wrongKind, cancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        var delivered = await DeliverAsync(reference, [1, 2, 3, 4]);
        Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);

        var order = await OrderAsync(reference);
        Assert.True(order.CanDownload);

        // The file the buyer receives is the one that was delivered, and it is not replaced afterwards.
        var again = await DeliverAsync(reference, [9, 9, 9]);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    private async Task<HttpResponseMessage> DeliverAsync(string reference, byte[] bytes)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(file, "file", "package.xlsx");
        return await _owner.PostAsync($"/api/orders/{reference}/file", form, cancellationToken);
    }

    [Fact]
    public async Task TheSeedingPathDoesNotExistUnlessASettingNamesIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var draft = await _owner.PostAsJsonAsync("/api/packages/drafts", new { formats = new[] { "pdf" } }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var id = (await draft.Content.ReadFromJsonAsync<DraftAnswer>(cancellationToken))!.Id;

        // This host sets neither Pilot setting beyond the two a buyer reads, so the backdated seeding path must answer as if it were
        // never mapped - not 403, which would tell a stranger that a route that can rewrite a payment's moment exists.
        var answer = await _owner.PostAsJsonAsync(
            "/api/orders/fixture/backdated",
            new { draftId = id, amount = 4200m, currency = "EGP", daysAgo = 40 },
            cancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Fact]
    public async Task AStrangerCanDoNoneOfIt()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var reference = await PlaceAsync();

        using var stranger = _factory!.CreateClient();
        stranger.DefaultRequestHeaders.Add("X-Sanf-Client", "web");

        var list = await stranger.GetAsync("/api/orders", cancellationToken);
        Assert.True(list.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        var place = await stranger.PostAsJsonAsync("/api/orders", new { draftId = "draft-1", amount = 1m, currency = "EGP" }, cancellationToken);
        Assert.True(place.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);

        var confirm = await stranger.PostAsJsonAsync(
            $"/api/orders/{reference}/confirm",
            new { settlementReference = "x", amount = 4200m, verifiedBy = "x" },
            cancellationToken);
        Assert.True(confirm.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TheReceiptsShowGrossRefundedAndKeptAsThreeSeparateNumbers()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var kept = await PlaceAsync();
        var keptPaid = await _owner.PostAsJsonAsync(
            $"/api/orders/{kept}/confirm",
            new { settlementReference = "bank-7781", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, keptPaid.StatusCode);

        var refunded = await PlaceAsync();
        var refundedPaid = await _owner.PostAsJsonAsync(
            $"/api/orders/{refunded}/confirm",
            new { settlementReference = "bank-7782", amount = 4200m, verifiedBy = "operator@sanfbox" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, refundedPaid.StatusCode);
        var givenBack = await _owner.PostAsJsonAsync(
            $"/api/orders/{refunded}/refund",
            new { amount = 1000m, reason = "one carton arrived damaged", by = "operator@sanfbox" },
            cancellationToken);
        Assert.Equal(HttpStatusCode.OK, givenBack.StatusCode);

        // Priced and never settled: it took nothing, so it must not reach the gross.
        _ = await PlaceAsync();

        var answer = await _owner.GetAsync("/api/orders/receipts", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        var receipts = await answer.Content.ReadFromJsonAsync<ReceiptsAnswer>(cancellationToken);

        var egp = Assert.Single(receipts!.Receipts);
        Assert.Equal("EGP", egp.Currency);
        Assert.Equal(3, egp.Orders);
        Assert.Equal(1, egp.Confirmed);
        Assert.Equal(8400m, egp.Gross);
        Assert.Equal(1000m, egp.Refunded);
        Assert.Equal(7400m, egp.Kept);
    }

}

/// <summary>The draft route's answer, of which the order only needs the id.</summary>
internal sealed record DraftAnswer(string Id);

/// <summary>One order as the route answers it.</summary>
internal sealed record OrderAnswer(
    string Reference,
    string State,
    decimal Amount,
    string Currency,
    DateTimeOffset? ConfirmedAt,
    DateTimeOffset? DownloadExpiresAt,
    bool CanDownload,
    string? RejectionReason,
    SettlementAnswer? Settlement,
    RefundAnswer? Refund);

internal sealed record OrderListAnswer(List<OrderAnswer> Orders);

/// <summary>The receipts route's answer: one row per currency, with what came in, what went back and what was kept.</summary>
internal sealed record ReceiptsAnswer(List<ReceiptAnswer> Receipts);

internal sealed record ReceiptAnswer(string Currency, int Orders, int Confirmed, decimal Gross, decimal Refunded, decimal Kept);

/// <summary>The grant route's answer: the buyer's link and when it closes.</summary>
internal sealed record GrantAnswer(string Reference, string DownloadUrl, DateTimeOffset? IssuedAt, DateTimeOffset? ExpiresAt);

internal sealed record SettlementAnswer(string Reference, decimal Amount, string VerifiedBy, DateTimeOffset VerifiedAt);

internal sealed record RefundAnswer(decimal Amount, string Reason, string RefundedBy, DateTimeOffset RefundedAt);
