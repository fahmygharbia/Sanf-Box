using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;

namespace SanfBox.Infrastructure.Documents;

/// <summary>
/// The .pdf: the approved cover page on its own, then one product per block on portrait pages, so the
/// pack is readable on a phone without zooming or turning the screen.
/// </summary>
public sealed class PdfPackWriter
{
    public byte[] Write(SanfBoxDocument document, IReadOnlyDictionary<string, byte[]> pictures)
    {
        ArgumentNullException.ThrowIfNull(document);

        // Everything the bundled fonts cannot draw is dropped here, before a single page is laid out.
        document = FontSafe.Document(document);

        ArabicFont.Register();
        QuestPDF.Settings.License = LicenseType.Community;

        // The second net. FontSafe has already dropped what the fonts cannot draw, and this makes a missed
        // character render as nothing rather than abort a build that has already read the whole channel.
        QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;

        return Document.Create(container =>
        {
            container.Page(page => Cover(page, document));
            container.Page(page => Blocks(page, document, pictures));
        }).GeneratePdf();
    }

    private static readonly CultureInfo ArabicCulture = CultureInfo.GetCultureInfo("ar-EG");

    private static void Cover(PageDescriptor page, SanfBoxDocument document)
    {
        page.Size(PageSizes.A4);
        page.Margin(28);
        page.DefaultTextStyle(style => style.FontFamily(ArabicFont.Family).FontColor("#1B2A3A"));

        page.Content().PaddingTop(28).AlignCenter().Column(column =>
        {
            column.Item().AlignCenter().Text(PackText.Title).FontSize(9).FontColor("#63727F");
            column.Item().PaddingTop(10).AlignCenter().Text(PackText.SupplierLine(document.Supplier)).FontSize(22).Bold();

            column.Item().PaddingTop(10).AlignCenter().Text(PackText.SupplierMeta(document.Supplier)).FontSize(10).FontColor("#63727F");

            if (PackText.Coverage(document) is { Length: > 0 } coverage)
            {
                column.Item().PaddingTop(4).AlignCenter().Text(coverage).FontSize(8.5f).FontColor("#63727F");
            }

            if (document.Supplier.AgentDirectedNote is { Length: > 0 } agentNote)
            {
                column.Item().PaddingTop(6).AlignCenter().Text(agentNote).FontSize(8).FontColor("#8A5A00");
            }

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
                text.Span(PackText.SourcePrefix(document.Supplier)).FontSize(7.5f);
                text.Hyperlink(PackText.ChannelUrl(document.Supplier), PackText.ChannelUrl(document.Supplier)).FontSize(7.5f).FontColor("#0F4C81").Underline();
                text.Span("  ·  آخر تحديث " + SanfBox.Domain.Exporting.ExportDates.At(document.GeneratedAt, SanfBox.Domain.Exporting.ExportDates.Zone)).FontSize(7.5f);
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

    /// <summary>
    /// One product per card, on a portrait page. The card has a header band with the row number, the
    /// name and the status, a rule, then the body: labelled groups of fields on the right where the
    /// reading starts, and the picture on the left. The post's full URL closes the card.
    /// </summary>
    private static void Blocks(PageDescriptor page, SanfBoxDocument document, IReadOnlyDictionary<string, byte[]> pictures)
    {
        page.Size(PageSizes.A4);
        page.Margin(18);
        page.DefaultTextStyle(style => style.FontFamily(ArabicFont.Family).FontColor("#1B2A3A").FontSize(9.5f));

        // Right to left: the title holds the right edge, the page numbers the left.
        page.Header().PaddingBottom(6).ContentFromRightToLeft().Row(row =>
        {
            row.RelativeItem().AlignRight().Text(text =>
            {
                text.Span(PackText.Title + "  ·  ").FontSize(8).FontColor("#63727F");
                text.Span(document.Supplier.Title).FontSize(8).Bold().FontColor("#63727F");
            });
            // The page counter is a number pair, not prose: it keeps its left-to-right reading even
            // though the line it sits on runs right to left.
            row.ConstantItem(60).AlignLeft().ContentFromLeftToRight().Text(text =>
            {
                text.DefaultTextStyle(style => style.FontSize(8).FontColor("#63727F"));
                text.CurrentPageNumber();
                text.Span(" / ");
                text.TotalPages();
            });
        });

        page.Content().Column(column =>
        {
            column.Spacing(9);
            foreach (var product in document.Products)
            {
                column.Item()
                    .ShowEntire()
                    .Border(0.7f)
                    .BorderColor("#D5DDE5")
                    .Column(card =>
                    {
                        // Right to left: the row number is the rightmost mark, then the name, then the
                        // status at the left edge of the band.
                        card.Item().Background("#F2F5F9").PaddingVertical(7).PaddingHorizontal(9).ContentFromRightToLeft().Row(header =>
                        {
                            header.RelativeItem().AlignRight().Text(text =>
                            {
                                text.Span(PackText.Number(product.Position) + "  ").FontSize(9).FontColor("#63727F");
                                text.Span(product.Name ?? "—").FontSize(13).Bold();
                            });
                            header.ConstantItem(80).AlignLeft().Text(PackText.Status(product.Status)).FontSize(8).FontColor("#63727F");
                        });

                        card.Item().LineHorizontal(0.7f).LineColor("#D5DDE5");

                        // Right to left: the fields take the right side, the picture the left edge.
                        card.Item().Padding(9).ContentFromRightToLeft().Row(body =>
                        {
                            body.Spacing(12);

                            // Right to left: prices rightmost, then stock, then the product data.
                            body.RelativeItem().ContentFromRightToLeft().Row(groups =>
                            {
                                groups.Spacing(10);
                                Group(groups, "الأسعار", ("سعر الوحدة", PackText.Price(product.UnitPrice), true), ("سعر الكرتونة", PackText.Price(product.CartonPrice), false));
                                Group(groups, "المخزون", ("قطع/كرتونة", PackText.Number(product.UnitsPerCarton), false), ("الكمية", PackText.Number(product.Quantity), false), ("مكرر", PackText.Number(product.RepostCount), false));
                                Group(groups, "بيانات المنتج", ("الكود", product.Sku ?? "—", false), ("التصنيف", PackText.Category(product.Category), false), ("المتاح", product.AvailabilityText, false), ("قُرئ", PackText.ReadLine(product), false));
                            });

                            body.ConstantItem(96).Column(picture =>
                            {
                                // Only bytes that really decode as a picture go in: one unusable
                                // picture would otherwise fail the whole file at download time.
                                if (product.ImageUrl is { } url
                                    && pictures.TryGetValue(url, out var bytes)
                                    && Decodes(bytes))
                                {
                                    // A capped height keeps the card's measured height honest, so the
                                    // next card fits on the page instead of being pushed to a new one.
                                    // Pinned to the left edge of its column: a narrow picture would
                                    // otherwise sit centred, away from the card's edge.
                                    picture.Item().AlignLeft().MaxHeight(120).Hyperlink(product.Permalink).Image(bytes).FitArea();
                                }
                                else
                                {
                                    picture.Item().AlignCenter().Text("—").FontSize(9).FontColor("#63727F");
                                }
                            });
                        });

                        card.Item().PaddingHorizontal(9).PaddingBottom(8).AlignRight().Text(text =>
                        {
                            text.Hyperlink(product.Permalink, product.Permalink)
                                .FontSize(9)
                                .FontColor("#0F4C81")
                                .Underline();
                        });
                    });
            }
        });

        page.Footer().PaddingTop(6).AlignCenter().Text(text =>
        {
            text.DefaultTextStyle(style => style.FontSize(7).FontColor("#63727F"));
            text.Span(PackText.Legend());
        });
    }

    /// <summary>True when the bytes are a picture QuestPDF can place; anything else is left out.</summary>
    private static bool Decodes(byte[] bytes)
    {
        var (width, height) = PerceptualHasherForDocuments.Size(bytes);
        return width > 0 && height > 0;
    }

    /// <summary>One labelled group inside a card: a small title, then its fields.</summary>
    private static void Group(RowDescriptor row, string title, params (string Label, string Value, bool Bold)[] fields)
    {
        row.RelativeItem().ContentFromRightToLeft().Column(column =>
        {
            column.Item().AlignRight().Text(title).FontSize(8).Bold().FontColor("#0F4C81");
            foreach (var (label, value, bold) in fields)
            {
                // Right to left: the label opens the line on the right, its value follows to the left.
                column.Item().PaddingTop(2).ContentFromRightToLeft().Text(text =>
                {
                    text.Span(label + " ").FontSize(7.5f).FontColor("#63727F");
                    var span = text.Span(value).FontSize(bold ? 10 : 9);
                    if (bold)
                    {
                        span.Bold();
                    }
                });
            }
        });
    }
}
