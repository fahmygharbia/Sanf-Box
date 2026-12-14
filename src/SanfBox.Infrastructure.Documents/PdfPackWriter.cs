using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;

namespace SanfBox.Infrastructure.Documents;

/// <summary>
/// The .pdf: a cover page of its own, then one table page after another. Columns are written in
/// reverse so the first column sits at the right edge, which is where an Arabic reader starts.
/// </summary>
public sealed class PdfPackWriter
{
    private static readonly (string Header, float Weight)[] Columns =
    [
        ("#", 0.5f),
        ("الصورة", 1.0f),
        ("اسم المنتج", 2.6f),
        ("الكود", 0.9f),
        ("التصنيف", 1.0f),
        ("سعر الوحدة", 0.9f),
        ("سعر الكرتونة", 0.9f),
        ("قطع/كرتونة", 0.8f),
        ("المتاح", 0.7f),
        ("المصدر", 2.1f),
        ("الحالة", 0.8f),
    ];

    public byte[] Write(SanfBoxDocument document, IReadOnlyDictionary<string, byte[]> pictures)
    {
        ArgumentNullException.ThrowIfNull(document);

        ArabicFont.Register();
        QuestPDF.Settings.License = LicenseType.Community;

        return Document.Create(container =>
        {
            container.Page(page => Cover(page, document));
            container.Page(page => Table(page, document, pictures));
        }).GeneratePdf();
    }

    private static readonly CultureInfo ArabicCulture = CultureInfo.GetCultureInfo("ar-EG");

    private static void Cover(PageDescriptor page, SanfBoxDocument document)
    {
        page.Size(PageSizes.A4.Landscape());
        page.Margin(28);
        page.DefaultTextStyle(style => style.FontFamily(ArabicFont.Family).FontColor("#1B2A3A"));

        page.Content().PaddingTop(28).AlignCenter().Column(column =>
        {
            column.Item().AlignCenter().Text(PackText.Title).FontSize(9).FontColor("#63727F");
            column.Item().PaddingTop(10).AlignCenter().Text(PackText.SupplierLine(document.Supplier)).FontSize(22).Bold();

            var meta = "@" + document.Supplier.Handle.Value
                + (document.Supplier.SubscriberCount is { } subscribers ? "  ·  " + FormatCount(subscribers) + " مشترك" : string.Empty);
            column.Item().PaddingTop(10).AlignCenter().Text(meta).FontSize(10).FontColor("#63727F");

            column.Item().PaddingTop(8).AlignCenter().Text(text =>
            {
                var contacts = PackText.ContactLinks(document.Supplier);
                for (var index = 0; index < contacts.Count; index++)
                {
                    var contact = contacts[index];
                    if (index > 0)
                    {
                        text.Span("  ·  ").FontSize(10).FontColor("#63727F");
                    }

                    if (contact.Url is { } url)
                    {
                        text.Hyperlink(contact.Text, url).FontSize(10).FontColor("#0F4C81").Underline();
                    }
                    else
                    {
                        text.Span(contact.Text).FontSize(10).FontColor("#63727F");
                    }
                }
            });

            column.Item().PaddingTop(34).AlignCenter().Width(460).Row(row =>
            {
                Stat(row, PackText.Number(document.Stats.Products), "منتج");
                Stat(row, PackText.Number(document.Stats.PostsRead), "بوست اتقرأ");
                Stat(row, PackText.Number(document.Stats.DuplicatesCollapsed), "بوست اتلم كتكرار");
                Stat(row, PackText.CurrencyWord(document.Currency), "العملة");
            });

            column.Item().PaddingTop(26).LineHorizontal(1).LineColor("#D5DDE5");

            column.Item().PaddingTop(14).AlignCenter().Text(text =>
            {
                text.DefaultTextStyle(style => style.FontSize(7.5f).FontColor("#63727F"));
                text.Span("المصدر: قناة تلجرام العامة ").FontSize(7.5f);
                text.Hyperlink(PackText.ChannelUrl(document.Supplier), PackText.ChannelUrl(document.Supplier)).FontSize(7.5f).FontColor("#0F4C81").Underline();
                text.Span("  ·  آخر تحديث " + document.GeneratedAt.ToString("d MMMM yyyy", ArabicCulture)).FontSize(7.5f);
                text.Span("\n" + PackText.Legend() + "\n" + PackText.OrderLegend()).FontSize(7.5f);
            });
        });
    }

    private static void Stat(RowDescriptor row, string value, string label)
    {
        row.RelativeItem().AlignCenter().Column(column =>
        {
            column.Item().AlignCenter().Text(value).FontSize(19).Bold().FontColor("#1B2A3A");
            column.Item().AlignCenter().Text(label).FontSize(8).FontColor("#63727F");
        });
    }

    private static void Table(PageDescriptor page, SanfBoxDocument document, IReadOnlyDictionary<string, byte[]> pictures)
    {
        page.Size(PageSizes.A4.Landscape());
        page.Margin(16);
        page.DefaultTextStyle(style => style.FontFamily(ArabicFont.Family).FontSize(8.5f));

        page.Content().Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                foreach (var column in Columns.Reverse())
                {
                    columns.RelativeColumn(column.Weight);
                }
            });

            table.Header(header =>
            {
                foreach (var column in Columns.Reverse())
                {
                    header.Cell()
                        .Background("#1B2A3A")
                        .PaddingVertical(6)
                        .PaddingHorizontal(4)
                        .AlignRight()
                        .Text(column.Header)
                        .FontColor(Colors.White)
                        .FontSize(7.5f);
                }
            });

            var row = 0;
            foreach (var product in document.Products)
            {
                var background = row++ % 2 == 0 ? "#FFFFFF" : "#F7F9FB";
                Cell(table, background, PackText.Status(product.Status));
                SourceCell(table, background, product);
                Cell(table, background, product.AvailabilityText);
                Cell(table, background, PackText.Number(product.UnitsPerCarton));
                Cell(table, background, PackText.Price(product.CartonPrice));
                Cell(table, background, PackText.Price(product.UnitPrice));
                Cell(table, background, PackText.Category(product.Category));
                Cell(table, background, product.Sku ?? "—");
                Cell(table, background, product.Name ?? "—", bold: true);

                var image = table.Cell().Background(background).Padding(3);
                if (product.ImageUrl is { } url && pictures.TryGetValue(url, out var bytes))
                {
                    image.Height(46).Hyperlink(product.Permalink).Image(bytes).FitArea();
                }
                else
                {
                    image.AlignCenter().Text("—").FontSize(8);
                }

                Cell(table, background, PackText.Number(product.Position));
            }
        });
    }

    private static void Cell(TableDescriptor table, string background, string value, bool bold = false)
    {
        var cell = table.Cell().Background(background).PaddingVertical(7).PaddingHorizontal(4).AlignRight();
        if (bold)
        {
            cell.Text(value).FontSize(8.5f).Bold();
        }
        else
        {
            cell.Text(value).FontSize(8.5f);
        }
    }

    /// <summary>The source cell reads "تلجرام" and under it the post, and both open the post.</summary>
    private static void SourceCell(TableDescriptor table, string background, ProductEntry product)
    {
        table.Cell()
            .Background(background)
            .PaddingVertical(5)
            .PaddingHorizontal(4)
            .AlignRight()
            .Hyperlink(product.Permalink)
            .Column(column =>
            {
                column.Item().AlignRight().Text(product.SourceLabel).FontSize(7.5f).FontColor("#63727F");
                column.Item().AlignRight().Text(product.Permalink).FontSize(6.8f).FontColor("#0F4C81").Underline();
            });
    }

    private static string FormatCount(int value) => value >= 1000
        ? (value / 1000.0).ToString("0.##", CultureInfo.InvariantCulture) + "K"
        : value.ToString(CultureInfo.InvariantCulture);
}
