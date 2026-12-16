namespace SanfBox.Api;

/// <summary>
/// Reading a named value out of a request body. <see cref="Enum.TryParse{TEnum}(string, bool, out TEnum)"/> answers
/// true for a number no member carries, so "2" would arrive at the domain as an unnamed value. Every route that reads
/// a name from a body goes through here instead: a value that is not a defined member is refused at the door.
/// </summary>
public static class RequestEnums
{
    /// <summary>
    /// Parses a name or a number and keeps it only when it names a real member. Empty, unknown and out-of-range
    /// values all answer false.
    /// </summary>
    public static bool TryParseDefined<TEnum>(string? value, out TEnum parsed)
        where TEnum : struct, Enum =>
        Enum.TryParse(value, ignoreCase: true, out parsed) && Enum.IsDefined(parsed);
}
