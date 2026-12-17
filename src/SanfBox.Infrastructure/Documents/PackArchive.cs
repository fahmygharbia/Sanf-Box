using System.IO.Compression;
using System.Text;

namespace SanfBox.Infrastructure.Documents;

/// <summary>
/// One pack as a single file a buyer can keep: the documents and the manifest that names them, zipped together.
///
/// The manifest goes inside the archive rather than beside it, because a checksum that travels separately from the files it describes
/// is a checksum somebody has to remember to keep. The entry names are the files' own names, so unzipping produces what a download of
/// each file would have produced - and the manifest is written first, so a reader opening the archive sees what it holds before it
/// sees the contents.
/// </summary>
public static class PackArchive
{
    public const string ManifestEntryName = "manifest.json";

    /// <summary>The archive, in memory: a pack is a document bundle, not a file the server has to keep.</summary>
    public static byte[] Zip(string manifestJson, IEnumerable<(string Name, byte[] Bytes)> files)
    {
        ArgumentNullException.ThrowIfNull(manifestJson);
        ArgumentNullException.ThrowIfNull(files);

        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, ManifestEntryName, Encoding.UTF8.GetBytes(manifestJson));

            foreach (var (name, bytes) in files)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                ArgumentNullException.ThrowIfNull(bytes);
                Write(archive, name, bytes);
            }
        }

        return stream.ToArray();
    }

    private static void Write(ZipArchive archive, string name, byte[] bytes)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);

        // Fixed timestamps: the same pack zipped twice has to produce the same bytes, or a checksum of the archive would change for a
        // reason nobody could explain.
        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var target = entry.Open();
        target.Write(bytes);
    }
}
