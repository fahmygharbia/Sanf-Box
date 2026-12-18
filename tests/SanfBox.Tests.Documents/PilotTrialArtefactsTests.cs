using System.IO.Compression;
using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using SanfBox.Application.Ports;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Exporting;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Tests.Documents;

/// <summary>
/// The trial's artefacts, built here so a person can open them: the same documents a pack carries, the manifest that names them with a
/// checksum each, and the archive that holds them. The database route is what issues them in the product; this writes the files a buyer
/// would receive so the check the acceptance line asks for - open the XLSX and the ZIP and hold them against the manifest - can be done
/// by a person on a machine with no database.
///
/// The files land in <see cref="OutputDirectory"/>, which the trial log names.
/// </summary>
public sealed class PilotTrialArtefactsTests
{
    /// <summary>Where the trial leaves the files it built. Not under the repository, so nothing here is committed by accident.</summary>
    public static readonly string OutputDirectory = Path.Combine(Path.GetTempPath(), "sanfbox-trial");

    [Fact]
    public async Task TheTrialWritesThePackAndItsManifestSoAPersonCanOpenThem()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var document = PackFixture.Document();
        var writer = new PackWriter();

        var docx = await writer.WriteAsync(document, new Dictionary<string, byte[]>(), PackFormat.Docx, cancellationToken);
        var pdf = await writer.WriteAsync(document, new Dictionary<string, byte[]>(), PackFormat.Pdf, cancellationToken);
        var xlsx = await writer.WriteAsync(document, new Dictionary<string, byte[]>(), PackFormat.Xlsx, cancellationToken);

        var files = new (string Name, byte[] Bytes)[]
        {
            ("pack.docx", docx),
            ("pack.pdf", pdf),
            ("pack.xlsx", xlsx),
        };

        var manifest = PackManifest.For(
            "trial-pack",
            document.Supplier.Title,
            document.Supplier.Handle.Value,
            version: null,
            document.GeneratedAt,
            files.Select(file => PackManifest.Entry(file.Name, Path.GetExtension(file.Name).TrimStart('.'), file.Bytes)).ToList(),
            limitations: []);

        var manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var archive = PackArchive.Zip(manifestJson, files);

        Directory.CreateDirectory(OutputDirectory);
        foreach (var file in files)
        {
            await File.WriteAllBytesAsync(Path.Combine(OutputDirectory, file.Name), file.Bytes, cancellationToken);
        }

        await File.WriteAllTextAsync(Path.Combine(OutputDirectory, "manifest.json"), manifestJson, cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(OutputDirectory, "pack.zip"), archive, cancellationToken);

        // What the manifest claims, held against the bytes on disk: a size, a checksum, and a row count in the workbook.
        foreach (var entry in manifest.Files)
        {
            var written = await File.ReadAllBytesAsync(Path.Combine(OutputDirectory, entry.FileName), cancellationToken);
            Assert.Equal(entry.Bytes, written.Length);
            Assert.Equal(entry.Sha256, PackManifest.Checksum(written));
        }

        using var workbook = SpreadsheetDocument.Open(new MemoryStream(xlsx), false);
        var workbookPart = workbook.WorkbookPart!;
        var worksheet = workbookPart.WorksheetParts.First().Worksheet
            ?? throw new InvalidOperationException("the workbook has no sheet");

        // A workbook stores text once in a shared table and puts an index in the cell, so reading the cell's own value gives a number
        // rather than a word. This is the reader a person's spreadsheet does, which is the point of opening the file rather than
        // trusting the writer that produced it.
        var shared = workbookPart.SharedStringTablePart?.SharedStringTable;
        var texts = worksheet.Descendants<Cell>()
            .Select(cell => cell.DataType is not null && cell.DataType.Value == CellValues.SharedString && shared is not null
                ? shared.ElementAt(int.Parse(cell.CellValue!.InnerText, System.Globalization.CultureInfo.InvariantCulture)).InnerText
                : cell.InlineString?.InnerText ?? cell.CellValue?.InnerText)
            .Where(text => !string.IsNullOrWhiteSpace(text))
            .ToList();

        // Every product that was selected has a row of its own, and the sheet holds no row that was not selected: the count a person
        // would read off the sheet is the selection's count, not the writer's opinion of it.
        var dataRows = worksheet.Descendants<Row>().Where(row => row.RowIndex is not null && row.RowIndex.Value > 1).ToList();
        Assert.Equal(document.Products.Count, dataRows.Count);

        var productNames = dataRows
            .Select(row => row.Elements<Cell>().FirstOrDefault() is { } first ? CellText(first, shared) : null)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList();

        foreach (var product in document.Products.Where(product => !string.IsNullOrWhiteSpace(product.Name)))
        {
            Assert.Contains(productNames, name => string.Equals(name, product.Name, StringComparison.Ordinal));
        }

        // The unnamed product is still a row a buyer sees, with the pack's own word for a value the supplier did not give.
        Assert.Equal(document.Products.Count(product => string.IsNullOrWhiteSpace(product.Name)), productNames.Count(name => name == "—"));

        // The archive holds the same three files, and the manifest travels inside it.
        using var reopened = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        var names = reopened.Entries.Select(entry => entry.FullName).ToList();
        foreach (var file in files)
        {
            Assert.Contains(file.Name, names);
        }

        Assert.Contains("manifest.json", names);

        Console.WriteLine($"trial artefacts: {OutputDirectory}");
        foreach (var file in files.Append((Name: "manifest.json", Bytes: Array.Empty<byte>())).Append((Name: "pack.zip", Bytes: Array.Empty<byte>())))
        {
            var path = Path.Combine(OutputDirectory, file.Name);
            Console.WriteLine($"  {file.Name} {new FileInfo(path).Length} bytes");
        }
    }

    /// <summary>A cell's text as a reader sees it: a shared-table index resolved, an inline string read, or the value itself.</summary>
    private static string? CellText(Cell cell, SharedStringTable? shared)
    {
        if (cell.DataType is not null && cell.DataType.Value == CellValues.SharedString && shared is not null)
        {
            return shared.ElementAt(int.Parse(cell.CellValue!.InnerText, System.Globalization.CultureInfo.InvariantCulture)).InnerText;
        }

        return cell.InlineString?.InnerText ?? cell.CellValue?.InnerText;
    }
}
