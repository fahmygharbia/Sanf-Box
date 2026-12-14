using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Extraction;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A channel writes its price lines and its stock notices where a name would go, so the guard has to
/// refuse them without also refusing a real product name, however short.
/// </summary>
public sealed class ProductNameGuardTests
{
    [Theory]
    [InlineData("سعر القطعه 155")]
    [InlineData("سعر الجمله 440 ج")]
    [InlineData("سعر القطعة 155 جنيه")]
    [InlineData("155 جنيه")]
    [InlineData("440 ج للكرتونه")]
    [InlineData("السعر 1200")]
    [InlineData("136ج")]
    [InlineData("٤٥٦٧٨٩٠٠٠٠")]
    public void APriceLineIsNotAName(string line)
    {
        Assert.Equal(ProductNameVerdict.PriceLine, ProductNameGuard.Judge(line));
    }

    [Theory]
    [InlineData("تم النفاذ")]
    [InlineData("غير متوفر")]
    [InlineData("نفذ من المخزن")]
    [InlineData("عرض جديد")]
    [InlineData("🔥 جديد 🔥")]
    [InlineData("للتواصل")]
    [InlineData("sold out")]
    public void AnAnnouncementIsNotAName(string line)
    {
        Assert.Equal(ProductNameVerdict.Announcement, ProductNameGuard.Judge(line));
    }

    [Theory]
    [InlineData("اااااااا")]
    [InlineData("ههههههههه")]
    [InlineData("!!!???###")]
    [InlineData("nw ee nn Nt aay")]
    public void BrokenCharactersAreNotAName(string line)
    {
        Assert.Equal(ProductNameVerdict.BrokenCharacters, ProductNameGuard.Judge(line));
    }

    [Theory]
    [InlineData("كرسي استحمام سيليكون للاطفال")]
    [InlineData("طقم صواني")]
    [InlineData("بامبرز")]
    [InlineData("لعبة عروسة باربي 2024")]
    [InlineData("شنطة مدرسية سبايدر مان")]
    [InlineData("حله ستانلس 3 قطع")]
    public void ARealNameSurvives(string line)
    {
        Assert.Equal(ProductNameVerdict.Accepted, ProductNameGuard.Judge(line));
    }
}
