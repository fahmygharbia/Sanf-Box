using System.Text.Json;
using SanfBox.Application.Catalogue;
using SanfBox.Application.Publishing;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Publishing;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Documents;

/// <summary>
/// What a published package carries and what it must never carry. The leak test runs over the serialised response, not over the
/// view: a field added to a product row later cannot reach a stranger's browser without failing here, because the package is a
/// selection written by name rather than a view over the console's row.
/// </summary>
public sealed class PublishedPackageTests
{
    private static readonly DateTimeOffset Published = new(2026, 12, 17, 18, 0, 0, TimeSpan.Zero);

    private static Publication Publication_() => Publication.Publish("token-1", "account-1", "draft-1", version: 3, Published);

    private static PublishedPackage Package(Money? approvedPrice = null) =>
        PublishedPackage.For(PackFixture.Document(), Publication_(), approvedPrice);

    private static string Json(PublishedPackage package) =>
        JsonSerializer.Serialize(package, new JsonSerializerOptions(JsonSerializerDefaults.Web));

    [Fact]
    public void EveryRowTheConsoleShowsIsPublished()
    {
        var document = PackFixture.Document();

        var rows = Package().Rows;

        Assert.Equal(document.Products.Count, rows.Count);

        // Every row, including the one the source published as a picture with no name: a sample that drops the rows it finds
        // awkward is exactly the cut-down sample the owner ruled out.
        foreach (var product in document.Products)
        {
            Assert.Contains(rows, row => row.Name == (product.Name ?? "—"));
        }
    }

    [Fact]
    public void NoSourceAddressNoHandleAndNoContactReachesThePayload()
    {
        var document = PackFixture.Document();
        var payload = Json(Package());

        // The supplier's own facts, each of which the console shows and the published package must not.
        Assert.DoesNotContain(document.Supplier.Handle.Value, payload, StringComparison.Ordinal);
        Assert.DoesNotContain(document.Supplier.Website ?? "\u0000", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("t.me", payload, StringComparison.OrdinalIgnoreCase);

        foreach (var contact in document.Supplier.Contacts)
        {
            Assert.DoesNotContain(contact.Value, payload, StringComparison.Ordinal);
        }

        foreach (var product in document.Products)
        {
            Assert.DoesNotContain(product.Permalink, payload, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The one legitimate difference between the two producers of a published row, stated where it can be seen: a pack document's
    /// entry and the catalogue query's row are different objects carrying the same offer, and a published package built from either
    /// must read the same. This is the test that stops a published package and a built one drifting apart - a merchant seeing
    /// something we never built is the failure it exists to catch.
    /// </summary>
    [Fact]
    public void TheTwoRowProducersReadTheSameOfferTheSameWay()
    {
        var entry = PackFixture.Document().Products[0];

        var fromEntry = PublishedRow.FromEntry(entry);
        var fromSearch = PublishedRows.FromSearch(new OfferSearchRow(
            OfferId: "offer-1",
            SupplierId: "supplier-1",
            SupplierTitle: "توريد طارق",
            ProductId: "product-1",
            Title: entry.Name,
            Category: entry.Category,
            SourceSku: entry.Sku,
            VariantName: null,
            SaleUnit: null,
            Price: entry.UnitPrice?.Amount,
            Currency: entry.UnitPrice?.Currency,
            Stock: StockState.Unknown,
            StockQuantity: null,
            ReadAt: entry.PublishedAt,
            SourceReference: entry.Permalink));

        Assert.Equal(fromEntry, fromSearch);
    }

    /// <summary>
    /// The published shape, named in full. A field added to the console's row cannot reach this payload at all, because the
    /// projection copies by name; a field added to the published row or the published package fails here until somebody writes it
    /// into these lists on purpose - which is the moment to ask whether a stranger should see it.
    /// </summary>
    [Fact]
    public void ThePublishedShapeIsNamedInFullSoNothingRidesAlong()
    {
        Assert.Equal(
            new[] { "ApprovedPrice", "ApprovedPriceCurrency", "ExpiresAt", "PublishedAt", "Rows", "SupplierTitle", "Version" },
            typeof(PublishedPackage).GetProperties().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal));

        Assert.Equal(
            new[] { "Availability", "CartonPrice", "Category", "Code", "Currency", "Name", "PublishedAt", "UnitPrice" },
            typeof(PublishedRow).GetProperties().Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal));
    }

    /// <summary>
    /// Stated in terms of the console's own type, so the property is checked against the thing it is a claim about: the console's
    /// row carries the source address and the channel label, and the published row carries neither.
    /// </summary>
    [Fact]
    public void AFieldOnTheConsoleRowIsNotPublishedByExisting()
    {
        var consoleFields = typeof(ProductEntry).GetProperties().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        var publishedFields = typeof(PublishedRow).GetProperties().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);

        Assert.Contains("Permalink", consoleFields);
        Assert.Contains("SourceText", consoleFields);
        Assert.DoesNotContain("Permalink", publishedFields);
        Assert.DoesNotContain("SourceText", publishedFields);
        Assert.DoesNotContain(publishedFields, name => name.Contains("Source", StringComparison.Ordinal));
    }

    [Fact]
    public void TheApprovedPriceSitsBesideTheSample()
    {
        var payload = Json(Package(new Money(4200m, "EGP")));

        Assert.Contains("4200", payload, StringComparison.Ordinal);
        Assert.Contains("EGP", payload, StringComparison.Ordinal);
    }

    [Fact]
    public void APackageWithNoApprovedPricePublishesNoPrice()
    {
        var package = Package();

        Assert.Null(package.ApprovedPrice);
        Assert.Null(package.ApprovedPriceCurrency);
    }

    [Fact]
    public void ALinkIsLiveInsideItsWindow()
    {
        var publication = Publication_();

        Assert.Equal(PublicationState.Live, publication.StateAt(Published));
        Assert.Equal(PublicationState.Live, publication.StateAt(Published.AddDays(6)));
    }

    [Fact]
    public void ALinkDiesWhenItsWindowEnds()
    {
        var publication = Publication_();

        Assert.Equal(PublicationState.Expired, publication.StateAt(publication.ExpiresAt));
        Assert.Equal(PublicationState.Expired, publication.StateAt(publication.ExpiresAt.AddDays(1)));
    }

    [Fact]
    public void ALinkDiesTheMomentItIsUnpublishedAndStaysDead()
    {
        var publication = Publication_().Unpublish(Published.AddHours(2));

        Assert.Equal(PublicationState.Unpublished, publication.StateAt(Published.AddHours(3)));
        // Unpublishing wins over the clock: a withdrawal is not undone by a window that has not closed yet.
        Assert.Equal(PublicationState.Unpublished, publication.StateAt(publication.ExpiresAt.AddDays(30)));
    }

    [Fact]
    public void TheWindowIsSevenDaysFromTheMomentItIsPublished()
    {
        var publication = Publication_();

        Assert.Equal(Published.AddDays(Publication.DefaultExpiryDays), publication.ExpiresAt);
    }
}
