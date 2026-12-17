using SanfBox.Domain.Exporting;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The manifest of an issued pack. What matters is that the checksum is the file's own - a manifest that hashed something else would
/// settle no argument - and that every file the pack carries is in it, because a missing entry is a file nobody can verify.
/// </summary>
public sealed class PackManifestTests
{
    private static readonly DateTimeOffset Issued = new(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2));

    private static PackManifest Manifest(params (string Name, string Format, byte[] Bytes)[] files) => PackManifest.For(
        "pack-1",
        "@sample-supplier",
        "مورد تجريبي",
        version: 2,
        Issued,
        files.Select(file => PackManifest.Entry(file.Name, file.Format, file.Bytes)).ToList(),
        ["اتقرأ جزء من المصدر."]);

    [Fact]
    public void TheChecksumIsTheFilesOwnAndAChangedByteChangesIt()
    {
        var bytes = new byte[] { 1, 2, 3 };
        var one = PackManifest.Entry("pack.xlsx", "XLSX", bytes);
        var two = PackManifest.Entry("pack.xlsx", "xlsx", bytes);
        var changed = PackManifest.Entry("pack.xlsx", "xlsx", [1, 2, 4]);

        Assert.Equal(one, two);
        Assert.Equal(64, one.Sha256.Length);
        Assert.NotEqual(one.Sha256, changed.Sha256);
        Assert.Equal(3, one.Bytes);
        Assert.Equal("xlsx", one.Format);
    }

    [Fact]
    public void EveryFileThePackCarriesIsListedWithItsOwnChecksum()
    {
        var manifest = Manifest(("pack.docx", "docx", [1]), ("pack.pdf", "pdf", [2, 2]), ("pack.xlsx", "xlsx", [3, 3, 3]));

        Assert.Equal(3, manifest.Files.Count);
        Assert.Equal(["docx", "pdf", "xlsx"], manifest.Files.Select(file => file.Format).ToArray());
        Assert.Equal(3, manifest.Files[2].Bytes);
        Assert.Equal(3, manifest.Files.Select(file => file.Sha256).Distinct().Count());
        Assert.Equal("pack-1", manifest.PackId);
        Assert.Equal(2, manifest.Version);
        Assert.Null(PackManifest.For("pack-2", "@sample-supplier", "مورد", null, Issued, [], []).Version);
    }

    [Fact]
    public void TheDateGoesThroughTheOneRuleThatDatesAnExport()
    {
        var manifest = Manifest(("pack.xlsx", "xlsx", [1]));

        // The same rule the documents use: absolute, in the configured zone, Arabic-Indic digits, and labelled as the export's own
        // date so it cannot be read as the day a source was read.
        Assert.Equal(ExportDates.Generated(Issued, ExportDates.Zone), manifest.IssuedOn);
        Assert.Contains("١٧", manifest.IssuedOn, StringComparison.Ordinal);
        Assert.DoesNotContain("2026", manifest.IssuedOn, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLimitationsAreTheOnesPassedInRatherThanInvented()
    {
        var manifest = Manifest(("pack.xlsx", "xlsx", [1]));

        Assert.Single(manifest.Limitations);
        Assert.Equal("اتقرأ جزء من المصدر.", manifest.Limitations[0]);
    }
}

/// <summary>
/// The consolidated bundle's manifest: several suppliers issued together, each keeping its own manifest rather than dissolving into one
/// flat list - two suppliers can both have a file called pack.xlsx, and a checksum with no supplier against it settles no argument.
/// </summary>
public sealed class ConsolidatedManifestTests
{
    private static readonly DateTimeOffset Issued = new(2026, 12, 17, 18, 0, 0, TimeSpan.FromHours(2));

    private static PackManifest Pack(string supplier, string file, byte[] bytes) => PackManifest.For(
        "pack-" + supplier,
        supplier,
        supplier,
        version: null,
        Issued,
        [PackManifest.Entry(file, "xlsx", bytes)],
        []);

    [Fact]
    public void EveryPackKeepsItsOwnManifestAndEveryFileKeepsItsSupplier()
    {
        var consolidated = ConsolidatedManifest.For(
            [Pack("مورد أ", "pack.xlsx", [1]), Pack("مورد ب", "pack.xlsx", [2])],
            Issued);

        Assert.Equal(2, consolidated.Packs.Count);
        Assert.Equal(2, consolidated.AllFiles.Count);
        Assert.Equal(["مورد أ", "مورد ب"], consolidated.AllFiles.Select(entry => entry.Supplier).ToArray());

        // The same file name in two packs is two different files, and the checksums say so.
        Assert.NotEqual(consolidated.AllFiles[0].File.Sha256, consolidated.AllFiles[1].File.Sha256);
        Assert.Equal(ExportDates.Generated(Issued, ExportDates.Zone), consolidated.IssuedOn);
    }
}
