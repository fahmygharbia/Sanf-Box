using System.Security.Cryptography;

namespace SanfBox.Domain.Exporting;

/// <summary>One file in an issued pack, with the checksum that proves it is the file that was issued.</summary>
public sealed record ManifestEntry(string FileName, string Format, int Bytes, string Sha256);

/// <summary>
/// What an issued pack contains, written down: every file with its size and its SHA-256, the day it was issued in words, and the
/// coverage and limitations the documents themselves state. A checksum is the difference between "we sent you a pack" and "this is the
/// pack we sent" - without it, a buyer and an operator arguing about a file have nothing to compare.
/// </summary>
public sealed record PackManifest(
    string PackId,

    /// <summary>The supplier as the buyer sees it - the title on the folder and on the document. A manifest that named only the handle
    /// would ask the buyer to recognise a string they never see anywhere else.</summary>
    string Supplier,

    /// <summary>The supplier's source handle, which is what a dispute is traced by: precise, stable, and the same in every account's
    /// build. Both are carried because one identifies and the other is recognised, and a manifest with only one of them is worse for
    /// the person receiving it.</summary>
    string SupplierHandle,

    /// <summary>The package version the files belong to, when there is one. A built pack carries no version of its own, so a manifest
    /// for one says null rather than inventing a number a buyer could quote back at us.</summary>
    int? Version,
    string IssuedOn,
    IReadOnlyList<ManifestEntry> Files,
    IReadOnlyList<string> Limitations)
{
    /// <summary>The one place a file's checksum is computed, so a manifest and a verifier cannot disagree about the algorithm.</summary>
    public static string Checksum(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }

    public static ManifestEntry Entry(string fileName, string format, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentException.ThrowIfNullOrWhiteSpace(format);
        ArgumentNullException.ThrowIfNull(bytes);

        return new ManifestEntry(fileName, format.ToLowerInvariant(), bytes.Length, Checksum(bytes));
    }

    /// <summary>
    /// A manifest for the files a build produced. The date goes through <see cref="ExportDates"/> like every other date an export
    /// prints, so a manifest cannot date itself in a third way, and the limitations are passed in rather than invented here: they are
    /// the same sentences the documents carry about what was and was not read.
    /// </summary>
    public static PackManifest For(
        string packId,
        string supplierHandle,
        string supplierTitle,
        int? version,
        DateTimeOffset issuedAt,
        IReadOnlyList<ManifestEntry> files,
        IReadOnlyList<string> limitations)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packId);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(limitations);

        // A build with no recorded title still names its supplier by the handle rather than leaving the field empty: an empty supplier
        // on a manifest is a manifest nobody can trace.
        return new PackManifest(
            packId,
            string.IsNullOrWhiteSpace(supplierTitle) ? (supplierHandle ?? string.Empty) : supplierTitle,
            supplierHandle ?? string.Empty,
            version,
            ExportDates.Generated(issuedAt, ExportDates.Zone),
            files,
            limitations);
    }
}

/// <summary>
/// Several suppliers' packs issued together. The consolidated bundle is the one an operator sends when a merchant asked for everything
/// they stock: one archive, one manifest, and inside it each supplier's own manifest rather than one flat list - because a checksum
/// with no supplier against it cannot be argued about usefully when two suppliers both have a "pack.xlsx".
/// </summary>
public sealed record ConsolidatedManifest(
    string IssuedOn,
    IReadOnlyList<PackManifest> Packs)
{
    public static ConsolidatedManifest For(IReadOnlyList<PackManifest> packs, DateTimeOffset issuedAt)
    {
        ArgumentNullException.ThrowIfNull(packs);

        return new ConsolidatedManifest(ExportDates.Generated(issuedAt, ExportDates.Zone), packs);
    }

    /// <summary>Every file across every pack, with the supplier kept beside it. What a reader checks against when a file is disputed.</summary>
    public IReadOnlyList<(string Supplier, ManifestEntry File)> AllFiles =>
        [.. Packs.SelectMany(pack => pack.Files.Select(file => (pack.Supplier, file)))];
}
