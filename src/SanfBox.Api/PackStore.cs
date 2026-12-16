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
    private static readonly string DocxContentType =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private readonly ConcurrentDictionary<string, BuiltPack> _packs = new(StringComparer.Ordinal);

    private readonly SanfBox.Infrastructure.Storage.PackFileStore? _files;

    public PackStore()
    {
    }

    public PackStore(SanfBox.Infrastructure.Storage.PackFileStore files) => _files = files;

    public string Save(BuildPackResult result, string? accountId = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        var writer = new PackWriter();
        var docx = writer.WriteAsync(result.Document, result.Pictures, PackFormat.Docx, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        var pdf = writer.WriteAsync(result.Document, result.Pictures, PackFormat.Pdf, CancellationToken.None)
            .GetAwaiter()
            .GetResult();

        // The day on the name is the day the pack was built, not the day someone opened the screen.
        var name = PackFileName.For(result.Document.Supplier.Title, result.Document.GeneratedAt, "docx");
        _packs[id] = new BuiltPack(docx, pdf, name, accountId);
        return id;
    }

    public object Summary(string id, BuildPackResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var document = result.Document;
        var report = SanfBox.Application.Building.PackQualityReport.Of(document);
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
            // SP-009: the rows that need a person, carried with the pack so the queue can be read without rebuilding it.
            quality = new
            {
                rows = report.Rows,
                ready = report.Ready,
                needsReview = report.NeedsReview,
                withoutName = report.WithoutName,
                withoutPrice = report.WithoutPrice,
                withoutSku = report.WithoutSku,
                withoutUnitsPerCarton = report.WithoutUnitsPerCarton,
                queue = SanfBox.Application.Building.QualityQueue.Of(document).Select(entry => new
                {
                    rowKey = entry.RowKey,
                    position = entry.Position,
                    name = entry.Name,
                    status = entry.Validation.Status.ToString(),
                    sentence = entry.Validation.Sentence,
                    reasons = entry.Validation.Reasons.Select(reason => reason.ToString()),
                }),
            },
            docx = $"/api/packs/{id}/pack.docx",
            pdf = $"/api/packs/{id}/pack.pdf",

            // The name the file arrives with. The screen sets it on the download itself, because a file fetched
            // by the page and saved from a blob has no header the browser reads a name from.
            docxName = NameFor(id, document.Supplier.Title, document.GeneratedAt, "docx"),
            pdfName = NameFor(id, document.Supplier.Title, document.GeneratedAt, "pdf"),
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

        var (docx, pdf, source, docxPath, pdfPath, builtAt, cacheOwner) = cached.Value;

        // The cached path is the one a restart takes, and it is where a guessed id used to download somebody else's
        // pack. It fails closed: a row with no owner is not served to anyone.
        if (cacheOwner is not { Length: > 0 } || !string.Equals(cacheOwner, accountId, StringComparison.Ordinal))
        {
            return Results.Json(
                new { error = "ملفات الباك ده مش موجودة. اضغط «استخرج من جديد» وهتتولد تاني." },
                statusCode: 404);
        }

        var files = _files ?? SanfBox.Infrastructure.Storage.PackFileStore.BesideApp();
        var bytes = format == PackFormat.Pdf
            ? files.Read(pdfPath) ?? (pdf.Length > 0 ? pdf : null)
            : files.Read(docxPath) ?? (docx.Length > 0 ? docx : null);

        if (bytes is null)
        {
            return Results.Json(
                new { error = "ملفات الباك ده مش موجودة. اضغط «استخرج من جديد» وهتتولد تاني." },
                statusCode: 404);
        }

        var name = NameFor(id, source, builtAt, format == PackFormat.Pdf ? "pdf" : "docx");
        return format == PackFormat.Pdf
            ? Results.File(bytes, "application/pdf", name)
            : Results.File(bytes, DocxContentType, name);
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

        // One name for both formats: the same pack, the same source, the same day.
        var stem = pack.Name[..^"docx".Length];
        return format == PackFormat.Pdf
            ? Results.File(pack.Pdf, "application/pdf", stem + "pdf")
            : Results.File(pack.Docx, DocxContentType, pack.Name);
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
    private sealed record BuiltPack(byte[] Docx, byte[] Pdf, string Name, string? AccountId);
}
