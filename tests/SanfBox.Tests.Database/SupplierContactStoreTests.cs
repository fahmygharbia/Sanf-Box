using SanfBox.Application.Suppliers;
using SanfBox.Domain.Channels;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The contact readings against a real engine on both: a contact comes back with the kind it was printed as, the value the page
/// printed and the date and source of the reading that found it; a new reading replaces the last one rather than piling up
/// beside it, because a page that stopped printing a number has stopped publishing it; and a supplier nobody has read answers
/// nothing at all, which is a different fact from a supplier that was read and publishes no contact.
/// </summary>
public abstract class SupplierContactStoreTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset First = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Second = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);

    private EfSupplierContactStore Store() => new(Context);

    [Fact]
    public async Task AReadingComesBackWithItsKindValueAndTheDateItWasRead()
    {
        var store = Store();
        var cancellationToken = TestContext.Current.CancellationToken;

        await store.SaveReadingAsync(
            "supplier-1",
            [new SupplierContact(ContactKind.Phone, "01278706667"), new SupplierContact(ContactKind.Username, "@kidsworldstore")],
            First,
            "https://t.me/kidsworldstore",
            cancellationToken);

        var reading = await store.ReadAsync("supplier-1", cancellationToken);
        Assert.NotNull(reading);
        Assert.Equal(First, reading!.ReadAt);
        Assert.Equal("https://t.me/kidsworldstore", reading.SourceReference);
        Assert.Equal(2, reading.Contacts.Count);
        Assert.Contains(reading.Contacts, contact => contact.Kind == ContactKind.Phone && contact.Value == "01278706667");
        Assert.Contains(reading.Contacts, contact => contact.Kind == ContactKind.Username && contact.Value == "@kidsworldstore");
    }

    [Fact]
    public async Task ASecondReadingReplacesTheFirstRatherThanAddingToIt()
    {
        var store = Store();
        var cancellationToken = TestContext.Current.CancellationToken;

        await store.SaveReadingAsync(
            "supplier-1",
            [new SupplierContact(ContactKind.Phone, "01278706667"), new SupplierContact(ContactKind.Email, "old@example.com")],
            First,
            "https://t.me/kidsworldstore",
            cancellationToken);

        // The page dropped the old address and printed a new number, and the same number again: one contact each.
        await store.SaveReadingAsync(
            "supplier-1",
            [new SupplierContact(ContactKind.Phone, "01000000000"), new SupplierContact(ContactKind.Phone, "01000000000")],
            Second,
            "https://t.me/kidsworldstore",
            cancellationToken);

        var reading = await store.ReadAsync("supplier-1", cancellationToken);
        Assert.NotNull(reading);
        Assert.Equal(Second, reading!.ReadAt);
        var contact = Assert.Single(reading.Contacts);
        Assert.Equal("01000000000", contact.Value);
    }

    [Fact]
    public async Task ASupplierNobodyReadAnswersNothing()
    {
        var store = Store();

        Assert.Null(await store.ReadAsync("supplier-never-read", TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OneSuppliersContactsAreNotAnothers()
    {
        var store = Store();
        var cancellationToken = TestContext.Current.CancellationToken;

        await store.SaveReadingAsync("supplier-1", [new SupplierContact(ContactKind.Phone, "01278706667")], First, "one", cancellationToken);
        await store.SaveReadingAsync("supplier-2", [new SupplierContact(ContactKind.Email, "two@example.com")], Second, "two", cancellationToken);

        var first = await store.ReadAsync("supplier-1", cancellationToken);
        Assert.Equal("01278706667", Assert.Single(first!.Contacts).Value);
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerSupplierContactStoreTests : SupplierContactStoreTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresSupplierContactStoreTests : SupplierContactStoreTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
