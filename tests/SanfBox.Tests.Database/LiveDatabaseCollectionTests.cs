namespace SanfBox.Tests.Database;

/// <summary>
/// One database, many test classes. Every class that resets the schema does it by deleting and recreating the same
/// database, so two of them running at once delete it out from under each other: the failures land on whichever test
/// happened to be mid-flight, they move between runs, and the name in the log is not the thing that was wrong. The
/// collection is what serializes them, and this test is what keeps a new class from quietly joining without it.
///
/// It needs no server: it reads the assembly, so it runs everywhere the project runs.
/// </summary>
public sealed class LiveDatabaseCollectionTests
{
    private const string Collection = "live-database";

    [Fact]
    public void EveryClassThatResetsTheDatabaseRunsInTheOneCollection()
    {
        var offenders = typeof(LiveDatabaseCollectionTests).Assembly
            .GetTypes()
            .Where(type => !type.IsAbstract && typeof(LiveDatabaseTests).IsAssignableFrom(type))
            .Where(type => !InTheCollection(type))
            .Select(type => type.FullName)
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"these classes reset the shared database but are not in the \"{Collection}\" collection, so they can run "
            + $"alongside another class that is deleting the same database: {string.Join(", ", offenders)}");

        // The route tests hold the database too, without deriving from the base class above.
        Assert.True(
            InTheCollection(typeof(AuthenticatedRouteTests)),
            $"{nameof(AuthenticatedRouteTests)} resets the shared database and must be in the \"{Collection}\" collection.");
    }

    private static bool InTheCollection(Type type) =>
        type.GetCustomAttributes(typeof(CollectionAttribute), inherit: false)
            .OfType<CollectionAttribute>()
            .Any(attribute => string.Equals(attribute.Name, Collection, StringComparison.Ordinal));
}
