using System.Collections.Concurrent;
using System.Globalization;
using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Api;

/// <summary>
/// Keeps the last few built packs in memory so the screen can download them. Both files are rendered
/// once, when the pack is built, and the download only hands over the bytes it already has: a file that
/// can fail while it is being made is a file the person clicks and never receives.
/// </summary>
public sealed class PackStore
{
    private readonly ConcurrentDictionary<string, BuiltPack> _packs = new(StringComparer.Ordinal);

    private readonly SanfBox.Infrastructure.Storage.PackFileStore? _files;

    public PackStore()
    {
    }

    public PackStore(SanfBox.Infrastructure.Storage.PackFileStore files) => _files = files;

    public string Save(BuildPackResult result, string? accountId = null, string? source = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        var writer = new PackWriter();

        // A withdrawn row is not sold: the files are written from the document without it. The summary keeps it, marked, so the
        // queue shows what happened to it.
        var document = SanfBox.Application.Building.WithdrawnRows.Without(result.Document, result.Withdrawn);
        var docx = writer.WriteAsync(document, result.Pictures, PackFormat.Docx, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        var pdf = writer.WriteAsync(document, result.Pictures, PackFormat.Pdf, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        var xlsx = writer.WriteAsync(document, result.Pictures, PackFormat.Xlsx, CancellationToken.None)
            .GetAwaiter()
            .GetResult();

        // The day on the name is the day the pack was built, not the day someone opened the screen.
        var name = PackFileName.For(document.Supplier.Title, document.GeneratedAt, "docx");
        _packs[id] = new BuiltPack(docx, pdf, xlsx, name, accountId, document.Supplier.Title, document.GeneratedAt, source);
        return id;
    }

    public object Summary(string id, BuildPackResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var document = SanfBox.Application.Building.WithdrawnRows.Without(result.Document, result.Withdrawn);
        var quality = SanfBox.Application.Building.QualitySummary.Of(result.Document, result.Withdrawn);
        return new
        {
            id,
            supplier = new
            {
                title = document.Supplier.Title,
                handle = document.Supplier.Handle.Value,
                url = document.Supplier.Website ?? document.Supplier.Handle.PublicUrl,
                contacts = document.Supplier.Contacts.Select(contact => new { kind = contact.Kind.ToString(), value = contact.Value }),
            },
            mode = result.Mode == SanfBox.Domain.Catalogue.PackMode.Vision ? "vision" : "ocr",
            reader = result.Reader,
            readerNote = result.ReaderNote,
            builtAt = document.GeneratedAt,
            stats = document.Stats,
            products = document.Products.Take(50).Select(product => new
            {
                position = product.Position,
                name = product.Name,
                sku = product.Sku,
                unitPrice = PackText.Price(product.UnitPrice),
                cartonPrice = PackText.Price(product.CartonPrice),
                unitsPerCarton = product.UnitsPerCarton,
                status = PackText.Status(product.Status),
                reposts = product.RepostCount,
                image = product.ImageUrl,
                link = product.Permalink,
            }),
            // SP-009: the facts about every row, so the queue can be derived later against the decisions of that moment.
            quality,
            docx = $"/api/packs/{id}/pack.docx",
            pdf = $"/api/packs/{id}/pack.pdf",
            xlsx = $"/api/packs/{id}/pack.xlsx",

            // The name the file arrives with. The screen sets it on the download itself, because a file fetched
            // by the page and saved from a blob has no header the browser reads a name from.
            docxName = NameFor(id, document.Supplier.Title, document.GeneratedAt, "docx"),
            pdfName = NameFor(id, document.Supplier.Title, document.GeneratedAt, "pdf"),
            xlsxName = NameFor(id, document.Supplier.Title, document.GeneratedAt, "xlsx"),
        };
    }

    /// <summary>The rendered bytes of a pack that was just built, for the cache to keep.</summary>
    public byte[] Bytes(BuildPackResult result, PackFormat format)
    {
        ArgumentNullException.ThrowIfNull(result);

        var writer = new PackWriter();
        return writer.WriteAsync(result.Document, result.Pictures, format, CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <summary>
    /// The built file, from this session's copy or from the cached pack. A cached pack exists so a person can
    /// fetch it again without a rebuild, so the bytes come out of the cache when the session has forgotten them.
    /// </summary>
    public async Task<IResult> FileAsync(
        string id,
        PackFormat format,
        SanfBox.Application.Suppliers.IPackCacheStore? cache,
        string? accountId,
        CancellationToken cancellationToken)
    {
        if (_packs.TryGetValue(id, out var built))
        {
            // A pack built in this process belongs to the account that asked for it. A wrong account gets the same
            // answer as a wrong id, so the id does not confirm that a pack exists.
            // Fail closed: a pack with no owner is not handed to anybody. Only a pack built for the account asking,
            // in this process, is served.
            if (built.AccountId is not { Length: > 0 } owner || !string.Equals(owner, accountId, StringComparison.Ordinal))
            {
                return Results.Json(
                    new { error = "ملفات الباك ده مش موجودة. اضغط «استخرج من جديد» وهتتولد تاني." },
                    statusCode: 404);
            }

            return File(id, format);
        }

        var cached = cache is null ? null : await cache.FindByPackIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (cached is null)
        {
            return Results.Json(
                new { error = "ملفات الباك ده مش موجودة. اضغط «استخرج من جديد» وهتتولد تاني." },
                statusCode: 404);
        }

        var (docx, pdf, source, docxPath, pdfPath, xlsxPath, builtAt, cacheOwner) = cached.Value;

        // The cached path is the one a restart takes, and it is where a guessed id used to download somebody else's
        // pack. It fails closed: a row with no owner is not served to anyone.
        if (cacheOwner is not { Length: > 0 } || !string.Equals(cacheOwner, accountId, StringComparison.Ordinal))
        {
            return Results.Json(
                new { error = "ملفات الباك ده مش موجودة. اضغط «استخرج من جديد» وهتتولد تاني." },
                statusCode: 404);
        }

        var bytes = format switch
        {
            PackFormat.Pdf => ReadCached(PackFormat.Pdf, pdf, pdfPath),
            PackFormat.Xlsx => ReadCached(PackFormat.Xlsx, [], xlsxPath),
            _ => ReadCached(PackFormat.Docx, docx, docxPath),
        };

        if (bytes is null)
        {
            return Results.Json(
                new { error = "ملفات الباك ده مش موجودة. اضغط «استخرج من جديد» وهتتولد تاني." },
                statusCode: 404);
        }

        var name = NameFor(id, source, builtAt, PackFileFacts.Extension(format));
        return Results.File(bytes, PackFileFacts.ContentType(format), name);
    }

    /// <summary>
    /// The built file's bytes and the name it should arrive with, for something that is not an HTTP response - a delivered order,
    /// for instance. Fails closed: a pack this session does not hold, or one built for another account, yields null rather than
    /// somebody else's file.
    /// </summary>
    public (byte[] Bytes, string Name)? TryFile(string id, PackFormat format, string? accountId)
    {
        if (!_packs.TryGetValue(id, out var pack))
        {
            return null;
        }

        if (pack.AccountId is not { Length: > 0 } owner || !string.Equals(owner, accountId, StringComparison.Ordinal))
        {
            return null;
        }

        var stem = pack.Name[..^PackFileFacts.Extension(PackFormat.Docx).Length];
        var bytes = format switch
        {
            PackFormat.Pdf => pack.Pdf,
            PackFormat.Xlsx => pack.Xlsx,
            _ => pack.Docx,
        };

        return (bytes, stem + PackFileFacts.Extension(format));
    }

    /// <summary>
    /// One cached file's bytes, read the way every download reads them: the path on disk first, the stored blob only when the path is gone.
    /// One reader for both the single-file download and the consolidated bundle, because two ways of reading pack bytes is how a bundle of
    /// empty documents ships looking like a success.
    /// </summary>
    public byte[]? ReadCached(PackFormat format, byte[] blob, string? path)
    {
        var files = _files ?? SanfBox.Infrastructure.Storage.PackFileStore.BesideApp();
        return files.Read(path) ?? (blob.Length > 0 ? blob : null);
    }

    /// <summary>
    /// What a manifest needs about a built pack: who it is for, when it was built, and every file with its bytes. Fails closed the same
    /// way the files do - a pack this session does not hold, or one built for another account, yields null.
    /// </summary>
    public (string Supplier, DateTimeOffset GeneratedAt, string? Source, IReadOnlyList<(string Name, string Format, byte[] Bytes)> Files)? TryManifest(string id, string? accountId)
    {
        if (!_packs.TryGetValue(id, out var pack))
        {
            return null;
        }

        if (pack.AccountId is not { Length: > 0 } owner || !string.Equals(owner, accountId, StringComparison.Ordinal))
        {
            return null;
        }

        var stem = pack.Name[..^PackFileFacts.Extension(PackFormat.Docx).Length];
        var files = new List<(string Name, string Format, byte[] Bytes)>
        {
            (stem + PackFileFacts.Extension(PackFormat.Docx), "docx", pack.Docx),
            (stem + PackFileFacts.Extension(PackFormat.Pdf), "pdf", pack.Pdf),
            (stem + PackFileFacts.Extension(PackFormat.Xlsx), "xlsx", pack.Xlsx),
        };

        return (pack.Supplier, pack.GeneratedAt, pack.Source, files);
    }

    public IResult File(string id, PackFormat format)
    {
        if (!_packs.TryGetValue(id, out var pack))
        {
            // The store lives in memory, so a restart forgets the packs it built. Saying that is better
            // than an empty body the browser reports as a failed download.
            return Results.Json(
                new { error = "ملف المنتجات ده مش موجود في الجلسة دي — السيرفر اتعاد تشغيله. استخرجه تاني وهتلاقي الملفين." },
                statusCode: 404);
        }

        // One name for every format: the same pack, the same source, the same day, and the extension the format is served as.
        var stem = pack.Name[..^PackFileFacts.Extension(PackFormat.Docx).Length];
        var bytes = format switch
        {
            PackFormat.Pdf => pack.Pdf,
            PackFormat.Xlsx => pack.Xlsx,
            _ => pack.Docx,
        };

        return Results.File(bytes, PackFileFacts.ContentType(format), stem + PackFileFacts.Extension(format));
    }

    /// <summary>
    /// A cached summary is the same shape, with the id the files are addressed by, the cache flag and the two
    /// names. The names are set here as well as at build time, because a row written by an older build has
    /// none in it, and a download with no name arrives as "pack".
    /// </summary>
    public object CachedSummary(string summaryJson, string id, string? source, DateTimeOffset builtAt)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(summaryJson)?.AsObject()
            ?? new System.Text.Json.Nodes.JsonObject();
        node["id"] = id;
        node["cached"] = true;
        node["builtAt"] = builtAt;
        node["docxName"] = NameFor(id, source, builtAt, "docx");
        node["pdfName"] = NameFor(id, source, builtAt, "pdf");
        return node;
    }

    /// <summary>The name this pack's files arrive with: the source, the day it was built, and the format.</summary>
    private string NameFor(string id, string? source, DateTimeOffset when, string extension)
    {
        var name = _packs.TryGetValue(id, out var pack) ? pack.Name : PackFileName.For(source, when, "docx");
        // One name for both formats: the same pack, the same source, the same day.
        return name[..^"docx".Length] + extension;
    }

    /// <summary>A pack that was built, and the account that asked for it. The account is what stops one person
    /// downloading another person's build by guessing an id.</summary>
    private sealed record BuiltPack(
        byte[] Docx,
        byte[] Pdf,
        byte[] Xlsx,
        string Name,
        string? AccountId,
        string Supplier,
        DateTimeOffset GeneratedAt,

        /// <summary>
        /// The handle or address this pack was built from, so the archive and manifest routes can ask the directory the same
        /// question the cached download asks. Without it those two routes served a withdrawn source's rows for as long as the
        /// process held the pack.
        /// </summary>
        string? Source);
}
