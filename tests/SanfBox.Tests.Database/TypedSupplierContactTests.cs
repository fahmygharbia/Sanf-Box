using SanfBox.Domain.Channels;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// A contact the operator records by hand, against a real engine on both. What only a database can show: the typed contact and the page's
/// reading live in one table and the next reading replaces the reading without deleting what somebody typed - which is the whole reason the
/// two are told apart by a column rather than by two tables that could drift.
/// </summary>
public abstract class TypedSupplierContactTests : LiveDatabaseTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 1, 0, 0, TimeSpan.Zero);

    private EfSupplierContactStore Store() => new(Context);

    [Fact]
    public async Task ATypedContactSurvivesAReadingAndTheReadingStillReplacesItself()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Store().AddTypedAsync(
            "supplier-1",
            new SupplierContact(ContactKind.WhatsApp, "+201001234567"),
            "owner@example.com",
            Now,
            cancellationToken);

        await Store().SaveReadingAsync(
            "supplier-1",
            [new SupplierContact(ContactKind.Email, "sales@example.com")],
            Now.AddMinutes(5),
            "@supplier-1",
            cancellationToken);

        // The page's answer is the reading; what the operator typed is still there and still marked as theirs.
        var reading = await Store().ReadAsync("supplier-1", cancellationToken);
        Assert.NotNull(reading);
        Assert.Equal([new SupplierContact(ContactKind.Email, "sales@example.com")], reading!.Contacts);

        var typed = await Store().TypedAsync("supplier-1", cancellationToken);
        var single = Assert.Single(typed);
        Assert.Equal(ContactKind.WhatsApp, single.Contact.Kind);
        Assert.Equal("+201001234567", single.Contact.Value);
        Assert.Equal("owner@example.com", single.RecordedBy);

        // A second reading replaces the first and still leaves the typed one alone.
        await Store().SaveReadingAsync(
            "supplier-1",
            [new SupplierContact(ContactKind.Email, "orders@example.com")],
            Now.AddMinutes(10),
            "@supplier-1",
            cancellationToken);

        var afterSecondRead = await Store().ReadAsync("supplier-1", cancellationToken);
        Assert.Equal([new SupplierContact(ContactKind.Email, "orders@example.com")], afterSecondRead!.Contacts);
        Assert.Single(await Store().TypedAsync("supplier-1", cancellationToken));
    }

    [Fact]
    public async Task RecordingTheSameContactTwiceIsOneContactAndRemovalOnlyTouchesTypedOnes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        await Store().SaveReadingAsync(
            "supplier-2",
            [new SupplierContact(ContactKind.Email, "sales@example.com")],
            Now,
            "@supplier-2",
            cancellationToken);

        await Store().AddTypedAsync("supplier-2", new SupplierContact(ContactKind.Phone, "+20223456789"), "first@example.com", Now, cancellationToken);
        await Store().AddTypedAsync("supplier-2", new SupplierContact(ContactKind.Phone, "+20223456789"), "second@example.com", Now.AddMinutes(1), cancellationToken);

        var typed = Assert.Single(await Store().TypedAsync("supplier-2", cancellationToken));
        Assert.Equal("second@example.com", typed.RecordedBy);

        // A published contact cannot be removed this way: the next read would put it back, and saying it went would be a lie.
        Assert.False(await Store().RemoveTypedAsync("supplier-2", ContactKind.Email, "sales@example.com", cancellationToken));
        Assert.True(await Store().RemoveTypedAsync("supplier-2", ContactKind.Phone, "+20223456789", cancellationToken));

        Assert.Empty(await Store().TypedAsync("supplier-2", cancellationToken));
        Assert.Single((await Store().ReadAsync("supplier-2", cancellationToken))!.Contacts);
    }
}

/// <summary>The same checks against SQL Server.</summary>
[Collection("live-database")]
public sealed class SqlServerTypedSupplierContactTests : TypedSupplierContactTests
{
    protected override string Engine => "SqlServer";

    protected override string ConnectionString => LiveDatabase.SqlServer();
}

/// <summary>The same checks against PostgreSQL.</summary>
[Collection("live-database")]
public sealed class PostgresTypedSupplierContactTests : TypedSupplierContactTests
{
    protected override string Engine => "Postgres";

    protected override string ConnectionString => LiveDatabase.Postgres();
}
