using System.IO.Compression;
using System.Text;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The pack as one file. What matters: the manifest travels inside the archive, every document is there with its own bytes, and the
/// same pack zipped twice is the same bytes - otherwise a checksum of the archive would change for no reason anybody could explain.
/// </summary>
public sealed class PackArchiveTests
{
    private static readonly (string Name, byte[] Bytes)[] Files =
    [
        ("pack.docx", [1, 2, 3]),
        ("pack.pdf", [4, 5, 6, 7]),
        ("pack.xlsx", [8]),
    ];

    [Fact]
    public void TheManifestTravelsInsideTheArchiveWithEveryFile()
    {
        var zip = PackArchive.Zip("{\"packId\":\"pack-1\"}", Files);

        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        Assert.Equal(["manifest.json", "pack.docx", "pack.pdf", "pack.xlsx"], archive.Entries.Select(entry => entry.FullName).ToArray());

        using var manifest = new StreamReader(archive.GetEntry("manifest.json")!.Open(), Encoding.UTF8);
        Assert.Equal("{\"packId\":\"pack-1\"}", manifest.ReadToEnd());

        using var xlsx = archive.GetEntry("pack.xlsx")!.Open();
        using var buffer = new MemoryStream();
        xlsx.CopyTo(buffer);
        Assert.Equal(new byte[] { 8 }, buffer.ToArray());
    }

    [Fact]
    public void TheSamePackZippedTwiceIsTheSameBytes()
    {
        Assert.Equal(PackArchive.Zip("{}", Files), PackArchive.Zip("{}", Files));
    }
}
