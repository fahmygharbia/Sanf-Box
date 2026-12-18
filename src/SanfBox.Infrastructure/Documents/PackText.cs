using SanfBox.Domain.Sources;
using System.Globalization;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;

namespace SanfBox.Infrastructure.Documents;

/// <summary>A line on the cover or in a cell, with where it should take the reader when clicked.</summary>
public sealed record PackLink(string Text, string? Url);

/// <summary>The words on the cover and in the cells, written once so both formats say the same thing.</summary>
public static class PackText
{
    public const string Title = "Sanf Box · ملف المنتجات";

    public const string Site = "sanfbox.com";

    public static string SupplierLine(SupplierIdentity supplier) => supplier.Title;

    public static string SourceLine(SupplierIdentity supplier) =>
        LeftToRight("@" + supplier.Handle.Value) + "  ·  " + LeftToRight("t.me/" + supplier.Handle.Value);

    /// <summary>The number as the supplier writes it locally, while the link keeps the full form.</summary>
    public static string DisplayPhone(string value) => value.StartsWith("+20", StringComparison.Ordinal)
        ? LeftToRight("0" + value[3..])
        : LeftToRight(value);

    /// <summary>Keeps a number, an address or a handle in one left-to-right run inside Arabic text.</summary>
    public static string LeftToRight(string value) => "\u200E" + value + "\u200E";

    public static string ChannelUrl(SupplierIdentity supplier) => supplier.Website ?? supplier.Handle.PublicUrl;

    /// <summary>The line under the supplier's name: a handle and its subscribers, or the shop's address.</summary>
    public static string SupplierMeta(SupplierIdentity supplier)
    {
        if (supplier.Website is { } website)
        {
            return supplier.Platform is { } platform ? website + "  ·  " + platform.InArabic() : website;
        }

        var meta = "@" + supplier.Handle.Value;
        if (supplier.SubscriberCount is { } subscribers)
        {
            meta += "  ·  " + Number(subscribers) + " مشترك";
        }

        return meta;
    }

    /// <summary>Where the data came from, named for what it is.</summary>
    public static string SourcePrefix(SupplierIdentity supplier) =>
        supplier.IsWebsite ? "المصدر: متجر إلكتروني " : "المصدر: قناة تلجرام العامة ";

    /// <summary>
    /// The line that says how much of the source was read, or nothing at all when the read was whole. A pack never
    /// claims a completeness its read did not have.
    /// </summary>
    public static string Coverage(SanfBox.Domain.Catalogue.SanfBoxDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var coverage = document.Coverage?.Sentence ?? string.Empty;
        if (document.PicturesNotRead <= 0)
        {
            return coverage;
        }

        // A picture nobody looked at is not a picture that showed nothing: the pack says how many were left out, so a
        // buyer is never shown a product list as though it were everything the post offered.
        var left = document.PicturesNotRead switch
        {
            1 => "وصورة واحدة في البوستات دي متقرتش",
            2 => "وصورتين في البوستات دي متقرتش",
            <= 10 => "و" + document.PicturesNotRead.ToString(System.Globalization.CultureInfo.InvariantCulture) + " صور في البوستات دي متقرتش",
            _ => "و" + document.PicturesNotRead.ToString(System.Globalization.CultureInfo.InvariantCulture) + " صورة في البوستات دي متقرتش",
        };

        const string reason = "الطلب الواحد بياخد عدد صور محدود";
        return coverage.Length == 0 ? left + " (" + reason + ")." : coverage + " · " + left + " (" + reason + ").";
    }

    /// <summary>The note a reviewer must see when the shop writes text aimed at agents.</summary>
    public static string AgentNote(SupplierIdentity supplier) => supplier.AgentDirectedNote ?? string.Empty;

    /// <summary>The currency as a merchant writes it, never a three letter code.</summary>
    public static string CurrencyWord(string code) => code switch
    {
        "" => "—",
        "EGP" => "جنيه مصري",
        "SAR" => "ريال سعودي",
        "AED" => "درهم إماراتي",
        "USD" => "دولار",
        _ => code,
    };

    /// <summary>Every contact on the cover, each with the place it should open.</summary>
    public static IReadOnlyList<PackLink> ContactLinks(SupplierIdentity supplier)
    {
        var links = new List<PackLink>();

        foreach (var whatsapp in supplier.OfKind(ContactKind.WhatsApp))
        {
            links.Add(new PackLink("https://wa.me/" + whatsapp.Value.Replace("+", string.Empty, StringComparison.Ordinal), "https://wa.me/" + whatsapp.Value.Replace("+", string.Empty, StringComparison.Ordinal)));
        }

        foreach (var phone in supplier.OfKind(ContactKind.Phone).Where(phone => supplier.OfKind(ContactKind.WhatsApp).All(whatsapp => whatsapp.Value != phone.Value)))
        {
            links.Add(new PackLink(DisplayPhone(phone.Value), "tel:" + phone.Value));
        }

        foreach (var email in supplier.OfKind(ContactKind.Email))
        {
            links.Add(new PackLink(LeftToRight(email.Value), "mailto:" + email.Value));
        }

        foreach (var username in supplier.OfKind(ContactKind.Username))
        {
            links.Add(new PackLink(LeftToRight("https://t.me/" + username.Value.TrimStart('@')), "https://t.me/" + username.Value.TrimStart('@')));
        }

        foreach (var website in supplier.OfKind(ContactKind.Website))
        {
            links.Add(new PackLink(LeftToRight("https://" + website.Value), "https://" + website.Value));
        }

        if (links.Count == 0)
        {
            links.Add(new PackLink("القناة مش ناشرة بيانات تواصل.", null));
        }

        return links;
    }

    public static string StatsLine(SanfBoxDocument document)
    {
        var stats = document.Stats;
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{stats.Products} منتج · {stats.PostsRead} بوست اتقرأ · {stats.DuplicatesCollapsed} بوست اتلم كتكرار · {CurrencyWord(document.Currency)}");
    }

    /// <summary>
    /// The days the package covers and when it was written. Both go through <see cref="SanfBox.Domain.Exporting.ExportDates"/>, so
    /// this line and the two writers' headers cannot date the same build three different ways - they did: an ISO day here, a
    /// Latin-digit header in the DOCX, an Arabic month in the PDF, and a hardcoded "UTC" that was true on the build machine and
    /// nowhere else.
    /// </summary>
    public static string WindowLine(SanfBoxDocument document) => string.Create(
        CultureInfo.InvariantCulture,
        $"{SanfBox.Domain.Exporting.ExportDates.Window(document.Window.From, document.Window.To, SanfBox.Domain.Exporting.ExportDates.Zone)} · {SanfBox.Domain.Exporting.ExportDates.Generated(document.GeneratedAt, SanfBox.Domain.Exporting.ExportDates.Zone)}");

    public static string Legend() =>
        "«—» يعني المنصة نفسها مش بتنشر الحقل ده، ومش معناها صفر. "
        + "الحالة: نص (المنتج متسمّى في البوست) · صورة فقط (بوست صورة بدون نص) · مقروء من الصورة (الاسم اتقرأ من الصورة) · "
        + "يحتاج مراجعة (رقم مطبوع على الصورة وإشاراته متضاربة، فمش بنحطه سعر ولا عدد).";

    public static string OrderLegend() =>
        "الترتيب: الأحدث أولًا، والصور المكررة بتتلم في صف واحد بعدد مرات التكرار.";

    /// <summary>
    /// The amount then its currency, in that order, with no left-to-right marker: the digits are a number
    /// run inside Arabic text, so a right-to-left line reads "1000 جنيه مصري" from the right.
    /// </summary>
    /// <summary>
    /// A price as the document prints it. The digits are folded to Arabic-Indic by the same rule the dates use: a price of 1000 in
    /// Latin digits beside a date in Arabic-Indic is one document with two number systems, and the product had exactly that in the
    /// artefact that leaves the building. InvariantCulture decides the decimal point; the digits are the reader's.
    /// </summary>
    public static string Price(Money? money) => money is { } value
        ? SanfBox.Domain.Exporting.ExportDates.Digits(value.Amount.ToString("0.##", CultureInfo.InvariantCulture))
          + (value.Currency is { } code && CurrencyWord(code) is { Length: > 0 } word ? " " + word : string.Empty)
        : "—";

    /// <summary>A count, in the digits an Arabic page reads. See <see cref="Price"/> for why.</summary>
    public static string Number(int? value) => value is { } number
        ? SanfBox.Domain.Exporting.ExportDates.Digits(number.ToString(CultureInfo.InvariantCulture))
        : "—";

    public static string Status(DataStatus status) => status switch
    {
        DataStatus.Text => "نص",
        DataStatus.ImageOnly => "صورة فقط",
        DataStatus.ImageRead => "مقروء من الصورة",
        DataStatus.NeedsReview => "يحتاج مراجعة",
        _ => "—",
    };

    public static string Category(string? value) => string.IsNullOrWhiteSpace(value) ? "—" : value;

    /// <summary>
    /// The day Sanf Box read the row, which is a different question from the day the source published it and from the day the
    /// file was built. One function for all three formats: a date printed by hand in each writer is how the product ended up
    /// with three ways of writing the same day. A row with no recorded read says so rather than borrowing the build day.
    /// </summary>
    public static string ReadLine(ProductEntry product)
    {
        ArgumentNullException.ThrowIfNull(product);
        return product.ObservedAt is { } read
            ? SanfBox.Domain.Exporting.ExportDates.At(read, SanfBox.Domain.Exporting.ExportDates.Zone)
            : "—";
    }

}
