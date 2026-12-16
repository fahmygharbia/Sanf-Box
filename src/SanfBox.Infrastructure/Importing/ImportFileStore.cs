using System.Security.Cryptography;
using System.Text;
using SanfBox.Application.Importing;

namespace SanfBox.Infrastructure.Importing;

/// <summary>Where the uploaded files are kept, and how a path is made safe.</summary>
public sealed class ImportFileStoreOptions
{
    public const string SectionName = "Importing:Files";

    /// <summary>The folder the files live in. Beside the program by default.</summary>
    public string? Root { get; set; }
}

/// <summary>
/// The bytes of an imported file, kept between the preview and the commit. Two rules hold it together: the name a file
/// is stored under is made from the account and the digest and never from the name the uploader gave, and a path read
/// back has to sit inside the account's own folder. A file name is outside input; a path built from one is how a write
/// ends up somewhere it was never meant to.
/// </summary>
public sealed class ImportFileStore : IImportFileStore
{
    private readonly ImportFileStoreOptions _options;

    public ImportFileStore(ImportFileStoreOptions options) => _options = options;

    private string Root => string.IsNullOrWhiteSpace(_options.Root)
        ? Path.Combine(AppContext.BaseDirectory, "imports")
        : _options.Root;

    public Task<string> SaveAsync(string accountId, string digest, ReadOnlySpan<byte> content, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(Root, FolderOf(accountId));
        Directory.CreateDirectory(folder);

        var name = digest + ".bin";
        var path = Path.Combine(folder, name);
        File.WriteAllBytes(path, content.ToArray());
        cancellationToken.ThrowIfCancellationRequested();

        // What is stored is the path relative to the root, so moving the folder does not orphan the rows.
        return Task.FromResult(Path.Combine(FolderOf(accountId), name));
    }

    public Task<Stream> OpenAsync(string accountId, string storedPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var root = Path.GetFullPath(Root);
        var full = Path.GetFullPath(Path.Combine(root, storedPath));
        var folder = Path.GetFullPath(Path.Combine(root, FolderOf(accountId)));

        // A stored path that escapes the account's folder is refused, not followed.
        if (!full.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("this file is not inside the account's import folder");
        }

        if (!File.Exists(full))
        {
            throw new FileNotFoundException("the imported file is no longer on disk", full);
        }

        return Task.FromResult<Stream>(File.OpenRead(full));
    }

    /// <summary>The account's folder: a hash, so an account id never becomes part of a path.</summary>
    private static string FolderOf(string accountId) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(accountId)))[..24];
}
