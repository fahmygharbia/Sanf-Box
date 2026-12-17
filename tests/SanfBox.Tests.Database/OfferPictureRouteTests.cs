using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Application.Catalogue;
using SanfBox.Domain.Catalogue;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The picture route over HTTP, which is what the viewer actually calls: the owning account gets the bytes, the same offer
/// asked for by another account is not found, an offer whose product has no picture is not found either, and the download
/// answer is an attachment. Those four are what the screen depends on and none of them was proven by a request before this.
/// </summary>
[Collection("live-database")]
public sealed class OfferPictureRouteTests : IAsyncLifetime
{
    private const string OwnerEmail = "owner@example.com";
    private const string OwnerPassword = "owner-password-1";
    private const string SecondEmail = "second@example.com";
    private const string SecondPassword = "second-password-1";

    private static readonly DateTimeOffset Now = new(2026, 12, 17, 1, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Bytes = [0x89, 0x50, 0x4E, 0x47, 0x01, 0x02];

    private string _connection = string.Empty;
    private WebApplicationFactory<Program>? _factory;
    private HttpClient _owner = null!;
    private HttpClient _second = null!;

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
        Assert.Equal(HttpStatusCode.OK, (await _owner.PostAsJsonAsync("/api/auth/sign-in", new { email = OwnerEmail, password = OwnerPassword }, cancellationToken)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await _owner.PostAsJsonAsync("/api/accounts", new { email = SecondEmail, role = "User", allowance = 5 }, cancellationToken)).StatusCode);
        _second = _factory.CreateClient();
        _second.DefaultRequestHeaders.Add("X-Sanf-Client", "web");
        Assert.Equal(HttpStatusCode.OK, (await _second.PostAsJsonAsync("/api/auth/sign-in", new { email = SecondEmail, password = SecondPassword }, cancellationToken)).StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync().ConfigureAwait(false);
        }
    }

    private async Task<(string Owner, string Second)> AccountsAsync(CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        await using var context = new SqlServerSanfBoxDbContext(options);
        var owner = await context.Accounts.AsNoTracking().FirstAsync(account => account.Email == OwnerEmail, cancellationToken);
        var second = await context.Accounts.AsNoTracking().FirstAsync(account => account.Email == SecondEmail, cancellationToken);
        return (owner.Id, second.Id);
    }

    /// <summary>Two offers for the owner: one whose product has a kept picture, one whose product has none.</summary>
    private async Task SeedAsync(string accountId, CancellationToken cancellationToken)
    {
        var services = _factory!.Services;
        var offers = services.GetRequiredService<IOfferStore>();

        var withPicture = ProductIdentity.For("supplier-1", "شامبو");
        var withoutPicture = ProductIdentity.For("supplier-1", "بلسم");

        await offers.SaveBatchAsync(
            accountId,
            [
                new ProductWithOffer(
                    new CatalogueProduct("product-1", accountId, withPicture, "شامبو", false, null, null, [], Now),
                    Offer("offer-1", accountId),
                    []),
                new ProductWithOffer(
                    new CatalogueProduct("product-2", accountId, withoutPicture, "بلسم", false, null, null, [], Now),
                    Offer("offer-2", accountId),
                    []),
            ],
            cancellationToken);

        await services.GetRequiredService<IProductPictures>()
            .KeepAsync(accountId, withPicture, "https://cdn.example/p/1.png", "image/png", Bytes, Now, cancellationToken);
    }

    private static SupplierOffer Offer(string offerId, string accountId) =>
        new(
            offerId,
            accountId,
            "supplier-1",
            "SKU-" + offerId,
            null,
            "قطعة",
            null,
            1,
            StockState.Known,
            5,
            // One revision id per offer: a revision id is a key of its own, so two offers sharing one is two rows the context
            // cannot track at once - which is what failed this seed on the first gate.
            [new OfferPriceRevision("revision-" + offerId, [new PriceTier(PriceKind.Unit, new Money(12m, "EGP"), saleUnit: "قطعة")], Now, Now, FieldSource.Text, "https://shop.example/p/1")]);

    [Fact]
    public async Task ThePictureRouteAnswersTheOwnerAndNobodyElse()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (owner, _) = await AccountsAsync(cancellationToken);
        await SeedAsync(owner, cancellationToken);

        var picture = await _owner.GetAsync("/api/catalogue/offers/offer-1/picture", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, picture.StatusCode);
        Assert.Equal("image/png", picture.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Bytes, await picture.Content.ReadAsByteArrayAsync(cancellationToken));

        var download = await _owner.GetAsync("/api/catalogue/offers/offer-1/picture?download=1", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition?.DispositionType);

        // An offer whose product has no picture is not found, exactly like an offer that is not this account's: the answer
        // never says which of the two it is.
        Assert.Equal(HttpStatusCode.NotFound, (await _owner.GetAsync("/api/catalogue/offers/offer-2/picture", cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _second.GetAsync("/api/catalogue/offers/offer-1/picture", cancellationToken)).StatusCode);
    }
}
