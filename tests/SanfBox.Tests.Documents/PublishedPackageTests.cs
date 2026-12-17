using System.Text.Json;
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
