using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Application.Catalogue;
using SanfBox.Domain.Catalogue;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The composition root, not a store built by hand. A store constructed inside a test proves the store works; it does not
/// prove the running host wires it, and this slice shipped twice with a writer that the host never passed. This test asks
/// the host for <see cref="IOfferStore"/> and saves through it, so an unwired or optional writer fails here.
/// </summary>
[Collection("live-database")]
public sealed class CatalogueCompositionTests : IAsyncLifetime
{
    private WebApplicationFactory<Program>? _factory;
    private string _connection = string.Empty;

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
            builder.UseSetting("Accounts:OwnerEmail", "owner@example.com");
            builder.UseSetting("Database:AutoMigrate", "false");
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static SupplierOffer Offer(string offerId, FieldSource minimumOrderSource, params OfferPriceRevision[] revisions)
    {
        var now = DateTimeOffset.UtcNow;
        return new SupplierOffer(
            offerId,
            "account-a",
            "supplier-1",
            "SKU-1",
            null,
            "piece",
            12,
            6,
            StockState.Known,
            4,
            revisions,
            now,
            minimumOrderSource);
    }

    [Fact]
    public async Task TheHostWritesFreshnessWhenAnOfferIsSaved()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var services = _factory!.Services;
        var store = services.GetRequiredService<IOfferStore>();
        var freshness = services.GetRequiredService<IOfferFieldFreshness>();

        await store.SaveOfferAsync(Offer("offer-single", FieldSource.Text), cancellationToken).ConfigureAwait(true);

        var states = await freshness.ReadAsync("offer-single", cancellationToken).ConfigureAwait(true);
        Assert.NotEmpty(states);
        Assert.Contains(states, state => state.Field == "minimumOrder" && state.ObservedAt is not null);

        // An offer that states no minimum order records none, through the same host.
        await store.SaveOfferAsync(Offer("offer-unstated", FieldSource.None), cancellationToken).ConfigureAwait(true);
        var unstated = await freshness.ReadAsync("offer-unstated", cancellationToken).ConfigureAwait(true);
        Assert.Contains(unstated, state => state.Field == "minimumOrder" && state.ObservedAt is null);
    }

    [Fact]
    public async Task TheHostWritesFreshnessWhenABatchIsSaved()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var services = _factory!.Services;
        var store = services.GetRequiredService<IOfferStore>();
        var freshness = services.GetRequiredService<IOfferFieldFreshness>();

        var product = new CatalogueProduct(
            "product-batch",
            "account-a",
            "manual:batch",
            "Batch product",
            titleInferred: false,
            sourceCategory: null,
            approvedCategory: null,
            [],
            DateTimeOffset.UtcNow);

        await store
            .SaveBatchAsync("account-a", [new ProductWithOffer(product, Offer("offer-batch", FieldSource.Text), [])], cancellationToken)
            .ConfigureAwait(true);

        var states = await freshness.ReadAsync("offer-batch", cancellationToken).ConfigureAwait(true);
        Assert.NotEmpty(states);
    }
}
