namespace SanfBox.Domain.Catalogue;

/// <summary>
/// When a cached pack may be served instead of reading the source again. One function, because a second copy of this
/// comparison is how the screen and the build end up telling different stories about the same row.
/// </summary>
public static class PackCacheFreshness
{
    /// <summary>True while the pack built at <paramref name="builtAt"/> is still inside the window in force.</summary>
    public static bool IsFresh(DateTimeOffset builtAt, int hours, DateTimeOffset now) => builtAt.AddHours(hours) > now;
}
