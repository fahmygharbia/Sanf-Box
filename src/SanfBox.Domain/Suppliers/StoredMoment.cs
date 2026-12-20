namespace SanfBox.Domain.Suppliers;

/// <summary>
/// The precision a stored moment keeps, in one place. PostgreSQL's <c>timestamptz</c> holds microseconds and .NET's ticks
/// are 100 nanoseconds, so a value written with tick precision cannot come back with its last digit intact - a fact that
/// showed up as a seven-tick difference in a database test rather than in any product behaviour.
/// </summary>
/// <remarks>
/// Two rules follow, and both live here so a later reader cannot apply one without the other. A moment that will be stored
/// is truncated to this precision before it is written, so the round trip is exact and an equality against what was written
/// is true. And a moment read from storage is compared against a clock value truncated the same way, so a comparison at the
/// boundary cannot turn on a digit the database never held.
/// </remarks>
public static class StoredMoment
{
    /// <summary>How many ticks one microsecond is.</summary>
    private const long TicksPerMicrosecond = 10;

    /// <summary>The same moment, cut to the precision storage keeps.</summary>
    public static DateTimeOffset Of(DateTimeOffset value) =>
        new(value.Ticks - (value.Ticks % TicksPerMicrosecond), value.Offset);
}
