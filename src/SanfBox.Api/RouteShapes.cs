namespace SanfBox.Api;

/// <summary>
/// The answers the routes send, in one place, as named methods rather than object literals inside a route lambda.
///
/// They are here for one reason: a capture of a screen is only worth what the stub behind it is worth, and a stub that drifts from the
/// route photographs a screen nobody will see. Two of those drifted and both were found by eye. A test cannot reflect over an anonymous
/// object built inside a lambda, but it can call a method and serialise what it returns - so the shapes live here, and
/// <c>RouteShapeTests</c> compares each one's property names against the fixtures the capture stub reads. A stub that changes without the
/// route changing, or a route that gains a field without the fixture, fails the unit suite.
///
/// Each method keeps the exact property names the routes have always sent; this is a move, not a rename.
/// </summary>
internal static class RouteShapes
{
    /// <summary>One supplier as the admin directory lists it: the kind in the screen's own words, and the value as stored.</summary>
    internal static object Supplier(SanfBox.Application.Suppliers.SupplierRecord row) => new
    {
        id = row.Id,
        kind = row.Kind == SanfBox.Application.Suppliers.SupplierKind.TelegramChannel ? "telegram" : "website",
        value = row.Value,
        title = row.Title,
        tags = row.Tags,
        createdAt = row.CreatedAt,
    };

    /// <summary>Who is signed in, and what is left of the account's allowance. The screen shows the numbers, not an id or a name.</summary>
    internal static object AuthMe(string? email, string? role, int? allowance, int? used, int? remaining) => new
    {
        email,
        role,
        allowance,
        used,
        remaining,
    };

    /// <summary>
    /// A supplier's business contacts, with the state that separates "never read" from "read and it publishes none" from
    /// "has contacts", and the sentence a person can send without writing it themselves.
    /// </summary>
    internal static object Contacts(
        string supplierId,
        string state,
        DateTimeOffset? readAt,
        string? source,
        IReadOnlyList<object> contacts) => new
    {
        supplierId,
        state,
        readAt,
        source,
        contacts,
    };

    /// <summary>One package draft: what it will contain, at which version, and the price an operator approved for it.</summary>
    internal static object PackageDraft(SanfBox.Domain.Packaging.PackageDraft draft) => new
    {
        id = draft.Id,
        supplierId = draft.SupplierId,
        formats = draft.Formats,
        rowCap = draft.RowCap,
        version = draft.Version,
        createdAt = draft.CreatedAt,
        approvedPrice = draft.ApprovedPrice,
        approvedPriceCurrency = draft.ApprovedPriceCurrency,
        hasApprovedPrice = draft.HasApprovedPrice,
    };
}
