namespace SanfBox.Infrastructure.Persistence;

/// <summary>
/// A pack that was built, kept so the screen can hand out the same files again after a restart. The
/// row stores what the pack was built from and the files themselves, one row per format.
/// </summary>
public sealed class PackRecord
{
    public required string Id { get; set; }

    public required string SupplierTitle { get; set; }

    /// <summary>The channel handle or the shop's address the pack was built from.</summary>
    public required string Source { get; set; }

    public DateTimeOffset BuiltAt { get; set; }

    public int ProductCount { get; set; }

    public int PostsRead { get; set; }

    public byte[] Docx { get; set; } = [];

    public byte[] Pdf { get; set; } = [];
}
