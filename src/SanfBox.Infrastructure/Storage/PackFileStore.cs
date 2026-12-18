using System.Security.Cryptography;

namespace SanfBox.Infrastructure.Storage;

/// <summary>
/// The finished pack files, on disk, addressed by their own hash. A Word file and a PDF of a few megabytes
/// do not belong in a database row: a row that big is what made a cache write take longer than the budget
/// meant to detect a lock, and a file on disk survives a restart, so a download still works afterwards.
/// </summary>
public sealed class PackFileStore
{
    private readonly string _root;

    public PackFileStore(string root) => _root = root;

    /// <summary>The default place: a folder next to the app, so a plain install needs no setting.</summary>
    public static PackFileStore BesideApp() =>
        new(Path.Combine(AppContext.BaseDirectory, "packs"));

    /// <summary>Writes the bytes and answers the path, or the same path again when the bytes are already there.</summary>
    public string Save(byte[] bytes, string extension)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);

        Directory.CreateDirectory(_root);
        var hash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var path = Path.Combine(_root, hash + "." + extension.TrimStart('.'));

        if (!File.Exists(path))
        {
            // Written beside the target and moved into place, so a half-written file is never served.
            var temporary = path + ".part";
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, overwrite: true);
        }

        return path;
    }

    /// <summary>
    /// Whether a pack could be written right now: the folder is created if it is missing, a probe file is written and removed.
    /// A readiness check that only looked at the folder's existence would pass on a read-only volume, and the first pack a
    /// person built would then fail in front of them instead of here.
    /// </summary>
    public (bool Writable, string? Reason) Probe()
    {
        try
        {
            Directory.CreateDirectory(_root);
            var probe = Path.Combine(_root, ".readiness");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return (true, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            return (false, error.Message);
        }
    }

    public byte[]? Read(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        return File.ReadAllBytes(path);
    }

    /// <summary>Removes a file the cache no longer references. A missing file is not an error.</summary>
    public void Delete(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // A file another reader holds stays where it is: the cache row is gone either way.
        }
    }
}
