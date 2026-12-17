using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SanfBox.Tests.Database;

/// <summary>
/// The composition root, resolved. A store registered with a dependency nothing provides compiles, passes every unit test and
/// fails on the first request that touches it - which is exactly what happened to the package draft store: its context factory
/// was resolved from the container as a <c>Func&lt;SanfBoxDbContext&gt;</c> that nothing registered, so both draft routes threw
/// on the deployed build. The route tests that would have caught it skip on a machine with no engine, so the first thing to see
/// it was the Database job. This needs no database at all: it starts the app with a connection string nothing answers on and asks
/// the container for every store the console registers.
/// </summary>
public sealed class CompositionTests
{
    [Fact]
    public void EveryStoreTheConsoleRegistersCanBeBuilt()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            // A connection string that answers nothing: the point is to build the object graph, not to reach an engine.
            builder.UseSetting(
                "ConnectionStrings:SanfBox",
                "Server=127.0.0.1,1433;Database=none;User Id=sa;Password=none;TrustServerCertificate=True;Connect Timeout=1");
            builder.UseSetting("Security:MasterKey", Convert.ToBase64String(new byte[32]));
            builder.UseSetting("Accounts:OwnerEmail", "owner@example.com");
            builder.UseSetting("Database:AutoMigrate", "false");
        });

        using var scope = factory.Services.CreateScope();

        // One line per store the console registers. A new store belongs here beside its registration: this is the only check that
        // builds it without a request and without a database.
        var stores = new[]
        {
            typeof(SanfBox.Application.Packaging.IPackageDraftStore),
            typeof(SanfBox.Application.Publishing.IPublicationStore),
            typeof(SanfBox.Application.Importing.IImportStore),
            typeof(SanfBox.Application.Catalogue.IOfferStore),
            typeof(SanfBox.Application.Catalogue.IProductPictures),
            typeof(SanfBox.Application.Suppliers.ISupplierDirectory),
            typeof(SanfBox.Application.Suppliers.ISupplierContactStore),
        };

        foreach (var store in stores)
        {
            Assert.NotNull(scope.ServiceProvider.GetRequiredService(store));
        }
    }
}
