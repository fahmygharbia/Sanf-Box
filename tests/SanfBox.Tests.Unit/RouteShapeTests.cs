using System.Text.Json;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The capture stub against the routes it answers.
///
/// A picture of a screen is worth what the stub behind it is worth, and twice now a stub drifted from its route and a picture showed a
/// defect the product did not have. Remembering to compare them is not a control. This is: every route whose answer is a named method in
/// <see cref="SanfBox.Api.RouteShapes"/> (or <see cref="global::PilotOrderViews"/>) is serialised here, and its property names are
/// compared to the fixture the stub serves. A field added to a route without the fixture, or a fixture that invents a field, fails here.
/// </summary>
public sealed class RouteShapeTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static Dictionary<string, string[]> Fixtures()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SanfBox.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var path = Path.Combine(directory!.FullName, "docs", "commercial", "evidence", "capture-fixtures.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.GetProperty("routes").EnumerateObject()
            .ToDictionary(route => route.Name, route => route.Value.EnumerateArray().Select(key => key.GetString()!).ToArray());
    }

    /// <summary>The property names a route's answer carries, read from the serialised answer itself rather than from the source.</summary>
    private static string[] KeysOf(object answer)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(answer, Json));
        return document.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray();
    }

    private static void AssertSameKeys(string route, object answer)
    {
        var fixture = Fixtures()[route];
        Assert.Equal(fixture.Order(StringComparer.Ordinal).ToArray(), KeysOf(answer));
    }

    [Fact]
    public void TheAuthAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        // The stub sent an id and a name the route never sends, and left out the three allowance numbers: a login picture that showed
        // an allowance would have photographed a blank the product does not have.
        AssertSameKeys("/api/auth/me", SanfBox.Api.RouteShapes.AuthMe("owner@example.com", "Owner", 40, 12, 28));
    }

    [Fact]
    public void TheSupplierAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        var row = new SanfBox.Application.Suppliers.SupplierRecord(
            "supplier-1",
            SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
            "tarekwholesale",
            "توريد طارق",
            ["مواد غذائية"],
            DateTimeOffset.Parse("2026-12-10T09:00:00+02:00", System.Globalization.CultureInfo.InvariantCulture),
            "owner@example.com");

        AssertSameKeys("/api/suppliers", SanfBox.Api.RouteShapes.Supplier(row));
    }

    [Fact]
    public void TheImportRunsAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        // The import screen reads an array, so the fixture is the run's own keys. Neither the account id nor the stored path is in the answer:
        // a screen has no use for them, and a picture of a path is a path somebody did not mean to draw.
        var run = new SanfBox.Domain.Importing.ImportRun(
            "run-1",
            "account-owner",
            "supplier-1",
            SanfBox.Domain.Importing.ImportSource.Xlsx,
            "stock-december.xlsx",
            "digest-1",
            41_000,
            "/var/sanfbox/imports/run-1.xlsx",
            41,
            2,
            0,
            SanfBox.Domain.Importing.ImportRunState.Previewed,
            DateTimeOffset.Parse("2026-12-18T05:10:00+02:00", System.Globalization.CultureInfo.InvariantCulture),
            null);

        var answer = SanfBox.Api.RouteShapes.ImportRuns([run]);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(answer, Json));
        var row = document.RootElement[0];

        var fixture = Fixtures()["/api/imports#run"].Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(fixture, row.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.False(row.TryGetProperty("accountId", out _));
        Assert.False(row.TryGetProperty("storedPath", out _));
    }

    [Fact]
    public void TheEmailProvidersAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        var provider = new SanfBox.Application.Email.EmailSettings(
            "provider-1",
            SanfBox.Application.Email.EmailProviderKind.Smtp,
            "الجيميل بتاع المحل",
            "smtp.gmail.com",
            587,
            "owner@example.com",
            "owner@example.com",
            true,
            "1a2b",
            true,
            DateTimeOffset.Parse("2026-12-17T20:00:00+02:00", System.Globalization.CultureInfo.InvariantCulture));

        var answer = SanfBox.Api.RouteShapes.EmailProviders([provider]);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(answer, Json));
        var row = document.RootElement[0];

        var fixture = Fixtures()["/api/email/providers#row"].Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(fixture, row.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void TheLastSentAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        var last = new SanfBox.Application.Email.OutboundEmail(
            "buyer@example.com",
            "ملف الشهر",
            DateTimeOffset.Parse("2026-12-18T04:30:00+02:00", System.Globalization.CultureInfo.InvariantCulture));

        AssertSameKeys("/api/email/last-sent", SanfBox.Api.RouteShapes.EmailLastSent(last)!);
        Assert.Null(SanfBox.Api.RouteShapes.EmailLastSent(null));
    }

    [Fact]
    public void TheCacheAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        // The cache screen reads an array, not an object, so the fixture is the entry's own keys. Its save button drew with no label in the
        // picture taken against a stub that answered none of this; the answer is here now, and the screen can be shot with rows in it.
        var entry = new SanfBox.Application.Suppliers.PackCacheSummary(
            "cache-1",
            SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
            "tarekwholesale",
            DateTimeOffset.Parse("2026-12-18T05:40:00+02:00", System.Globalization.CultureInfo.InvariantCulture),
            41,
            12,
            "vision",
            180_000,
            240_000);

        var answer = SanfBox.Api.RouteShapes.Cache([entry]);
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(answer, Json));
        var row = document.RootElement[0];

        var fixture = Fixtures()["/api/cache#entry"].Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(fixture, row.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());

        // The sum the screen prints is the answer's own arithmetic, not the screen's: a picture that adds two numbers up itself is a picture
        // that can disagree with the API about how big a pack is.
        Assert.Equal(420_000, row.GetProperty("bytes").GetInt32());
    }

    [Fact]
    public void TheSettingsAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        // The settings screen and the cache screen both read this, and neither was photographed with an answer in it: the stub answered
        // none of it. The three cache-hours numbers are the point of the answer - what he set, the deployment's default, and the one in
        // force - so the shape carries all three rather than the one that is easy.
        var current = new SanfBox.Application.Settings.AppSettings(20, true, LocalOnly: false, GeminiEnabled: true, CloudflareEnabled: true, SupplierCacheHours: null);
        var quotas = new SanfBox.Application.Settings.AccountQuotas(50, 2000, 200, 60, 2);

        var answer = SanfBox.Api.RouteShapes.Settings(current, 24, quotas, 3);
        AssertSameKeys("/api/settings", answer);

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(answer, Json));
        var root = document.RootElement;

        var quotaKeys = Fixtures()["/api/settings#quotas"].Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(quotaKeys, root.GetProperty("quotas").EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());

        var rangeKeys = Fixtures()["/api/settings#range"].Order(StringComparer.Ordinal).ToArray();
        foreach (var range in new[] { "cacheHoursRange", "sampleSizeRange" })
        {
            Assert.Equal(rangeKeys, root.GetProperty(range).EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
        }

        Assert.Equal(24, root.GetProperty("supplierCacheHoursInForce").GetInt32());
    }

    [Fact]
    public void TheJobsAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        // The jobs picture was taken against a stub that answered none of this route, so the screen sat on its loading line and the queue's
        // table was never photographed. The stub answers it now, and the answer it serves is this one field for field.
        var job = new SanfBox.Application.Jobs.JobRecord(
            "job-8f21",
            "build",
            "tarekwholesale",
            "account-owner",
            "{}",
            "Running",
            "worker-1",
            DateTimeOffset.Parse("2026-12-18T06:10:00+02:00", System.Globalization.CultureInfo.InvariantCulture),
            1,
            40,
            null);

        AssertSameKeys("/api/jobs", SanfBox.Api.RouteShapes.Jobs([job]));

        using var document = JsonDocument.Parse(JsonSerializer.Serialize(SanfBox.Api.RouteShapes.Jobs([job]), Json));
        var row = document.RootElement.GetProperty("jobs")[0];
        var fixture = Fixtures()["/api/jobs#job"].Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(fixture, row.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void TheDraftAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        var draft = new SanfBox.Domain.Packaging.PackageDraft(
            "draft-4f2a",
            "account-owner",
            "supplier-1",
            ["pdf", "docx"],
            2000,
            3,
            DateTimeOffset.Parse("2026-12-17T19:00:00+02:00", System.Globalization.CultureInfo.InvariantCulture),
            4500m,
            "EGP");

        AssertSameKeys("/api/packages/drafts", SanfBox.Api.RouteShapes.PackageDraft(draft));
    }

    [Fact]
    public void TheOrderAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        // The settlement and refund blocks are the two the stub was missing: a refunded order photographed without its refund reads as an
        // order that took the money and gave nothing back.
        var order = new SanfBox.Domain.Publishing.PilotOrder(
            "ORD-2026-0007",
            "account-owner",
            "draft-4f2a",
            3,
            4500m,
            "EGP",
            DateTimeOffset.Parse("2026-12-17T20:15:00+02:00", System.Globalization.CultureInfo.InvariantCulture));

        AssertSameKeys(
            "/api/orders",
            global::PilotOrderViews.Of(order, DateTimeOffset.Parse("2026-12-18T05:00:00+02:00", System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void TheResultsAnswerAndItsRowCarryExactlyWhatTheCaptureFixtureServes()
    {
        // The row is the shape a compared price arrives in too, because both routes now build it from this one method.
        var row = new SanfBox.Application.Catalogue.OfferSearchRow(
            "offer-1",
            "supplier-1",
            "توريد طارق",
            "product-1",
            "شاي كشري ٢٥٠ جرام",
            "مواد غذائية",
            "TEA-250",
            null,
            "كرتونة",
            576m,
            "EGP",
            SanfBox.Domain.Catalogue.StockState.InStock,
            40,
            DateTimeOffset.Parse("2026-12-17T18:40:00+02:00", System.Globalization.CultureInfo.InvariantCulture),
            "tarekwholesale");

        var found = new SanfBox.Application.Catalogue.OfferSearchResult([row], false, 500);

        AssertSameKeys("/api/catalogue/results", SanfBox.Api.RouteShapes.Results(found));
        AssertSameKeys("/api/catalogue/results#row", SanfBox.Api.RouteShapes.ResultRow(row));

        // The row must carry the supplier's name, and it must not be the id: a column headed "supplier" that prints
        // "supplier-1" is the defect this key exists to prevent, and it reached a screenshot once.
        using var serialised = JsonDocument.Parse(JsonSerializer.Serialize(SanfBox.Api.RouteShapes.ResultRow(row), Json));
        var supplier = serialised.RootElement.GetProperty("supplier").GetString();
        Assert.Equal("توريد طارق", supplier);
        Assert.NotEqual(row.SupplierId, supplier);
        Assert.False(string.IsNullOrWhiteSpace(supplier));
    }

    [Fact]
    public void TheRecentPacksAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        var pack = new SanfBox.Application.Suppliers.PackCacheSummary(
            "pack-9c31",
            SanfBox.Application.Suppliers.SupplierKind.TelegramChannel,
            "tarekwholesale",
            DateTimeOffset.Parse("2026-12-17T18:40:00+02:00", System.Globalization.CultureInfo.InvariantCulture),
            128,
            0,
            null,
            48211,
            91230,
            "{}",
            "account-owner");

        AssertSameKeys("/api/packs/recent", SanfBox.Api.RouteShapes.RecentPacks([pack]));
    }

    [Fact]
    public void TheDirectoryAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        // The directory screen had no picture at all until this route answered, and its answer was built by a static function inside Program.cs
        // where no test could reach it. It is a named shape now, and the stub serves the same keys.
        var entry = new SanfBox.Application.Suppliers.DirectoryEntry(
            "supplier-1",
            "توريد طارق",
            SanfBox.Domain.Suppliers.SupplierVisibility.Visible,
            [
                new SanfBox.Domain.Suppliers.SupplierSource(
                    SanfBox.Domain.Suppliers.SourceKind.TelegramChannel,
                    "tarekwholesale",
                    SanfBox.Domain.Suppliers.SourceStatus.Qualified,
                    "owner@example.com",
                    DateTimeOffset.Parse("2026-12-10T09:00:00+02:00", System.Globalization.CultureInfo.InvariantCulture)),
            ],
            ["جملة"],
            "مواد غذائية",
            "القاهرة");

        AssertSameKeys("/api/directory", SanfBox.Api.RouteShapes.Directory(entry, DateTimeOffset.Parse("2026-12-20T12:00:00+02:00", System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void TheTemplateAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        var template = new SanfBox.Application.Email.EmailTemplate("موضوع", "نص فيه {{name}}", "زر");

        AssertSameKeys("/api/email/template", SanfBox.Api.RouteShapes.ResetTemplate(template));
    }

    [Fact]
    public void TheBuyerPageAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        // The page a buyer opens with no account, and the one screen where a field the route does not send would be visible to somebody outside
        // the business. It was an inline anonymous object until the screen got a picture; it is a named shape now, and the stub serves its keys.
        var answer = SanfBox.Api.RouteShapes.OrderPage(
            "SB-2026-0041",
            "Confirmed",
            1250m,
            "EGP",
            "tarekwholesale-7.xlsx",
            true,
            true,
            null,
            DateTimeOffset.Parse("2026-12-21T18:40:00+02:00", System.Globalization.CultureInfo.InvariantCulture),
            "إنستاباي على 01000000000",
            "owner@example.com");

        AssertSameKeys("/api/orders/page/{token}", answer);
    }

    [Fact]
    public void TheReceiptsRowCarriesExactlyWhatTheCaptureFixtureServes()
    {
        // What the order screen prints above its table: what came in, what went back and the difference. A field added to this
        // record is a figure an operator reads, so the shape is pinned here beside the route that answers it.
        var row = new SanfBox.Domain.Publishing.CurrencyReceipts("EGP", 3, 1, 8400m, 1000m);

        AssertSameKeys("/api/orders/receipts", global::PilotOrderViews.Receipts([row])[0]);
    }

    [Fact]
    public void TheContactsAnswerCarriesExactlyWhatTheCaptureFixtureServes()
    {
        AssertSameKeys(
            "/api/suppliers/{id}/contacts",
            SanfBox.Api.RouteShapes.Contacts("supplier-1", "read", DateTimeOffset.Parse("2026-12-17T18:40:00+02:00", System.Globalization.CultureInfo.InvariantCulture), "tarekwholesale", []));
    }
}
