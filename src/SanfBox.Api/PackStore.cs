using System.Collections.Concurrent;
using System.Globalization;
using SanfBox.Application.Building;
using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Documents;

namespace SanfBox.Api;

/// <summary>Keeps the last few built packs in memory so the screen can download them.</summary>
public sealed class PackStore
{
    private readonly ConcurrentDictionary<string, BuildPackResult> _packs = new(StringComparer.Ordinal);

    public string Save(BuildPackResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var id = Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);
        _packs[id] = result;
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
                link = product.Permalink,
            }),
            docx = $"/api/packs/{id}/pack.docx",
            pdf = $"/api/packs/{id}/pack.pdf",
        };
    }

    public IResult File(string id, PackFormat format)
    {
        if (!_packs.TryGetValue(id, out var result))
        {
            return Results.NotFound();
        }

        var writer = new SanfBox.Infrastructure.Documents.PackWriter();
        var bytes = writer.WriteAsync(result.Document, result.Pictures, format, CancellationToken.None).GetAwaiter().GetResult();
        return format == PackFormat.Pdf
            ? Results.File(bytes, "application/pdf", "supplier-pack.pdf")
            : Results.File(bytes, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", "supplier-pack.docx");
    }
}
