using SanfBox.Domain.Importing;

namespace SanfBox.Tests.Unit;

/// <summary>
/// SP-005's mapping rules, written as the tests that hold them: Arabic and English headers mean the same field, a
/// duplicated field is reported instead of one column being picked, an unknown column is reported and ignored, and a
/// header that differs only in the decoration a real file carries still maps.
/// </summary>
public sealed class ImportMappingTests
{
    [Fact]
    public void ArabicAndEnglishHeadersMapTheSameWay()
    {
        var arabic = ImportMapping.Map(["اسم المنتج", "الكود", "السعر", "سعر الكرتونة", "العملة"]);
        var english = ImportMapping.Map(["Product Name", "SKU", "Unit Price", "Carton Price", "Currency"]);

        Assert.Empty(arabic.Faults);
        Assert.Empty(english.Faults);
        Assert.Equal(ImportField.Title, arabic.Columns[0].Field);
        Assert.Equal(ImportField.Sku, arabic.Columns[1].Field);
        Assert.Equal(ImportField.UnitPrice, arabic.Columns[2].Field);
        Assert.Equal(ImportField.CartonPrice, arabic.Columns[3].Field);
        Assert.Equal(ImportField.Currency, arabic.Columns[4].Field);

        foreach (var field in new[] { ImportField.Title, ImportField.Sku, ImportField.UnitPrice, ImportField.CartonPrice, ImportField.Currency })
        {
            Assert.True(arabic.HasField(field), field.ToString());
            Assert.Equal(english.IndexOf(field), arabic.IndexOf(field));
        }
    }

    [Fact]
    public void TwoColumnsThatMeanOneFieldAreReportedAndNeitherOfThemIsUsed()
    {
        var map = ImportMapping.Map(["name", "اسم المنتج", "price"]);

        var fault = Assert.Single(map.Faults);
        Assert.Equal("ambiguous-header", fault.Code);
        Assert.Contains(ImportField.Title.ToString(), fault.Detail, StringComparison.Ordinal);
        Assert.Null(map.IndexOf(ImportField.Title));
        Assert.False(map.HasField(ImportField.Title));
        Assert.Equal(2, map.IndexOf(ImportField.UnitPrice));
    }

    [Fact]
    public void AnUnknownColumnIsReportedAndTheRestOfTheFileStillMaps()
    {
        var map = ImportMapping.Map(["name", "colour", "price"]);

        var fault = Assert.Single(map.Faults);
        Assert.Equal("unknown-header", fault.Code);
        Assert.Contains("colour", fault.Detail, StringComparison.Ordinal);
        Assert.Equal(0, map.IndexOf(ImportField.Title));
        Assert.Equal(2, map.IndexOf(ImportField.UnitPrice));
        Assert.Equal(ImportField.Unknown, map.Columns[1].Field);
    }

    [Fact]
    public void AnEmptyHeaderIsNotReportedAsAnUnknownOne()
    {
        var map = ImportMapping.Map(["name", "", "  "]);

        Assert.Empty(map.Faults);
        Assert.Equal(0, map.IndexOf(ImportField.Title));
    }

    [Fact]
    public void DecorationInTheHeaderDoesNotChangeItsMeaning()
    {
        // A tatweel and a zero-width joiner are what a real Arabic file carries; neither changes the word.
        var map = ImportMapping.Map(["سـعر الكرتونة", "اســم المنتج", "\u200fالكود"]);

        Assert.Empty(map.Faults);
        Assert.Equal(ImportField.CartonPrice, map.Columns[0].Field);
        Assert.Equal(ImportField.Title, map.Columns[1].Field);
        Assert.Equal(ImportField.Sku, map.Columns[2].Field);
    }

    [Fact]
    public void TheFieldOfAnUnknownWordIsUnknownRatherThanTheNearestField()
    {
        Assert.Equal(ImportField.Unknown, ImportMapping.FieldOf("اللون"));
        Assert.Equal(ImportField.Unknown, ImportMapping.FieldOf(null));
        Assert.Equal(ImportField.Unknown, ImportMapping.FieldOf("   "));
        Assert.Equal(ImportField.Unit, ImportMapping.FieldOf("الوحدة"));
    }
}
