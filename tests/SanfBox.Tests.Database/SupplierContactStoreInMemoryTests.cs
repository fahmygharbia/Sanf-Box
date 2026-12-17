using Microsoft.EntityFrameworkCore;
using SanfBox.Domain.Channels;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The contact store over the real model in memory, so its rules can be checked without a database server: a reading keeps the
/// kind, the value and the date it was read; a second reading replaces the first, because a page that stopped printing a number
/// has stopped publishing it; and a supplier nobody read answers nothing. The two engines are covered by the live tests beside
/// this one - these are the rules, and they do not depend on which engine runs them.
/// </summary>
public sealed class SupplierContactStoreInMemoryTests
{
    private static readonly DateTimeOffset First = new(2026, 12, 17, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Second = new(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);

    private sealed class SeedContext : SanfBoxDbContext
    {
        public SeedContext(DbContextOptions<SeedContext> options) : base(options)
        {
        }
    }

    private static EfSupplierContactStore NewStore()
    {
        var options = new DbContextOptionsBuilder<SeedContext>()
            .UseInMemoryDatabase("contacts-" + Guid.NewGuid().ToString("N"))
            .Options;

        return new EfSupplierContactStore(() => new SeedContext(options));
    }

    [Fact]
    public async Task AReadingComesBackWithItsKindValueAndDate()
    {
        var store = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;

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
    }

    [Fact]
    public async Task ASecondReadingReplacesTheFirstAndADuplicateIsOneContact()
    {
        var store = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;

        await store.SaveReadingAsync(
            "supplier-1",
            [new SupplierContact(ContactKind.Phone, "01278706667"), new SupplierContact(ContactKind.Email, "old@example.com")],
            First,
            "one",
            cancellationToken);

        await store.SaveReadingAsync(
            "supplier-1",
            [new SupplierContact(ContactKind.Phone, "01000000000"), new SupplierContact(ContactKind.Phone, "01000000000")],
            Second,
            "one",
            cancellationToken);

        var reading = await store.ReadAsync("supplier-1", cancellationToken);
        Assert.NotNull(reading);
        Assert.Equal(Second, reading!.ReadAt);
        Assert.Equal("01000000000", Assert.Single(reading.Contacts).Value);
    }

    [Fact]
    public async Task ASupplierNobodyReadAnswersNothing()
    {
        Assert.Null(await NewStore().ReadAsync("supplier-never-read", Xunit.TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OneSuppliersContactsAreNotAnothers()
    {
        var store = NewStore();
        var cancellationToken = Xunit.TestContext.Current.CancellationToken;

        await store.SaveReadingAsync("supplier-1", [new SupplierContact(ContactKind.Phone, "01278706667")], First, "one", cancellationToken);
        await store.SaveReadingAsync("supplier-2", [new SupplierContact(ContactKind.Email, "two@example.com")], Second, "two", cancellationToken);

        var first = await store.ReadAsync("supplier-1", cancellationToken);
        Assert.Equal("01278706667", Assert.Single(first!.Contacts).Value);
    }
}
