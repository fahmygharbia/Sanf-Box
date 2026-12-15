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

    public string Save(BuildPackResult result)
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

        var name = PackFileName.For(result.Document.Supplier.Title, DateTimeOffset.UtcNow, "docx");
        _packs[id] = new BuiltPack(docx, pdf, name);
        return id;
    }

    /// <summary>Keeps bytes that were already rendered - a cached pack is handed over, not rebuilt.</summary>
    public string SaveCached(byte[] docx, byte[] pdf, string? source)
    {
        ArgumentNullException.ThrowIfNull(docx);
        ArgumentNullException.ThrowIfNull(pdf);

        var id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        var name = PackFileName.For(source, DateTimeOffset.UtcNow, "docx");
        _packs[id] = new BuiltPack(docx, pdf, name);
        return id;
    }

    public object Summary(string id, BuildPackResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var document = result.Document;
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
            docx = $"/api/packs/{id}/pack.docx",
            pdf = $"/api/packs/{id}/pack.pdf",
        };
    }

    /// <summary>The rendered bytes of a pack that was just built, for the cache to keep.</summary>
    public byte[] Bytes(BuildPackResult result, PackFormat format)
    {
        ArgumentNullException.ThrowIfNull(result);

        var writer = new PackWriter();
        return writer.WriteAsync(result.Document, result.Pictures, format, CancellationToken.None).GetAwaiter().GetResult();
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

    private sealed record BuiltPack(byte[] Docx, byte[] Pdf, string Name);
}
