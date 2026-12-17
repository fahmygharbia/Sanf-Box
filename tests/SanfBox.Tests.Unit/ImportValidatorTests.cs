using SanfBox.Domain.Importing;

namespace SanfBox.Tests.Unit;

/// <summary>
/// SP-005's row rules, written as the tests that hold them. Each test names the code that produced the refusal, so a
/// test cannot pass because something else happened to refuse the row.
/// </summary>
public sealed class ImportValidatorTests
{
    private static ColumnMap Map(params string[] headers) => ImportMapping.Map(headers);

    [Fact]
    public void ArabicIndicDigitsAndAThousandsCommaReadAsANumber()
    {
        var map = Map("اسم المنتج", "السعر");
        var (rows, faults) = ImportValidator.Read([["شامبو", "\u0661\u0662\u0663\u0664"], ["بلسم", "1,250.5"]], map);

        Assert.Empty(faults);
        Assert.Equal(2, rows.Count);
        Assert.Equal(1234m, rows[0].UnitPrice);
        Assert.Equal(1250.5m, rows[1].UnitPrice);
    }

    [Fact]
    public void ARowWithoutANameIsReportedAndTheRestOfTheFileStillImports()
    {
        var map = Map("name", "price");
        var (rows, faults) = ImportValidator.Read([["", "40"], ["بلسم", "55"]], map);

        var fault = Assert.Single(faults);
        Assert.Equal("missing-title", fault.Code);
        Assert.Equal(2, fault.Row);
        Assert.Equal("title", fault.Field);
        var row = Assert.Single(rows);
        Assert.Equal("بلسم", row.Title);
        Assert.Equal(55m, row.UnitPrice);
    }

    [Fact]
    public void ANegativePriceIsReportedRatherThanStored()
    {
        var map = Map("name", "price");
        var (rows, faults) = ImportValidator.Read([["شامبو", "-40"]], map);

        Assert.Empty(rows);
        var fault = Assert.Single(faults);
        Assert.Equal("negative-number", fault.Code);
        Assert.Equal("unitPrice", fault.Field);
    }

    [Fact]
    public void APriceThatIsNotANumberIsReportedWithWhatTheFileSaid()
    {
        var map = Map("name", "price");
        var (rows, faults) = ImportValidator.Read([["شامبو", "حوالي ٤٠"]], map);

        Assert.Empty(rows);
        var fault = Assert.Single(faults);
        Assert.Equal("bad-number", fault.Code);
        // The reason says what is wrong and does not echo the cell: the screen puts the field's word in front of it.
        Assert.Equal("مش رقم.", fault.Detail);
    }

    [Fact]
    public void ACurrencyThatIsNotAThreeLetterCodeIsReported()
    {
        var map = Map("name", "currency");
        var (rows, faults) = ImportValidator.Read([["شامبو", "جنيه"]], map);

        Assert.Empty(rows);
        var fault = Assert.Single(faults);
        Assert.Equal("bad-currency", fault.Code);
        Assert.Equal("currency", fault.Field);
    }

    [Fact]
    public void ACurrencyWrittenInLowerCaseIsKeptAsTheCodeItIs()
    {
        var map = Map("name", "currency");
        var (rows, faults) = ImportValidator.Read([["شامبو", "egp"]], map);

        Assert.Empty(faults);
        Assert.Equal("EGP", Assert.Single(rows).Currency);
    }

    [Fact]
    public void AFileWithNoPriceColumnImportsNoPriceAndInventsNone()
    {
        var map = Map("name", "category");
        var (rows, faults) = ImportValidator.Read([["شامبو", "عناية"]], map);

        Assert.Empty(faults);
        var row = Assert.Single(rows);
        Assert.Null(row.UnitPrice);
        Assert.Null(row.CartonPrice);
        Assert.Null(row.Currency);
        Assert.Equal("عناية", row.Category);

        // The cell was empty, so the row states no minimum order: the floor of one belongs where a minimum order is used,
        // not here, or every blank cell records a reading of a quantity nobody wrote.
        Assert.Null(row.MinimumOrder);
    }

    [Fact]
    public void AUnitsPerCartonOfZeroOrAFractionIsReported()
    {
        var map = Map("name", "units per carton");
        var (rows, faults) = ImportValidator.Read([["شامبو", "0"], ["بلسم", "2.5"]], map);

        Assert.Empty(rows);
        Assert.Equal(2, faults.Count);
        Assert.All(faults, fault => Assert.Equal("bad-whole-number", fault.Code));
        Assert.All(faults, fault => Assert.Equal("unitsPerCarton", fault.Field));
    }

    [Fact]
    public void AnEmptyRowIsSkippedRatherThanReported()
    {
        var map = Map("name", "price");
        var (rows, faults) = ImportValidator.Read([["", ""], ["  ", " "], ["شامبو", "40"]], map);

        Assert.Empty(faults);
        Assert.Single(rows);
    }

    [Fact]
    public void ARowNumberCountsFromTwoSoItMatchesTheLineInThePersonsFile()
    {
        var map = Map("name", "price");
        var (_, faults) = ImportValidator.Read([["شامبو", "40"], ["بلسم", "x"]], map);

        Assert.Equal(3, Assert.Single(faults).Row);
    }

    [Fact]
    public void TheSameBytesAreTheSameDigestAndDifferentBytesAreNot()
    {
        var first = ImportValidator.DigestOf("name,price\nشامبو,40"u8);
        var again = ImportValidator.DigestOf("name,price\nشامبو,40"u8);
        var other = ImportValidator.DigestOf("name,price\nشامبو,41"u8);

        Assert.Equal(first, again);
        Assert.NotEqual(first, other);
        Assert.Equal(64, first.Length);
    }

    [Fact]
    public void ACleanFileSaysSoAndAFileWithAFaultDoesNot()
    {
        var map = Map("name", "price");
        var (rows, faults) = ImportValidator.Read([["شامبو", "40"]], map);
        var clean = new ImportPreview("d", ImportSource.Csv, "a.csv", map, rows, faults, map.Faults);
        Assert.True(clean.IsClean);

        var (rows2, faults2) = ImportValidator.Read([["", "40"]], map);
        var dirty = new ImportPreview("d", ImportSource.Csv, "a.csv", map, rows2, faults2, map.Faults);
        Assert.False(dirty.IsClean);
    }

    /// <summary>
    /// Every key the validator can put on a fault has a word a person can read. Written the other way round from the map - it
    /// drives the validator with a bad value for each field and asks the labels for what came back - so a key added to a
    /// refusal fails here instead of reaching a screen as an English identifier or as "حقل".
    /// </summary>
    [Fact]
    public void EveryKeyARefusalCanNameHasAWordForIt()
    {
        var map = Map("name", "price", "carton", "units per carton", "minimum order", "currency");
        var (_, faults) = ImportValidator.Read(
            [
                ["", "40", "50", "12", "6", "EGP"],          // no name
                ["شامبو", "مش رقم", "50", "12", "6", "EGP"],  // unit price is not a number
                ["بلسم", "40", "مش رقم", "12", "6", "EGP"],   // carton price is not a number
                ["صابون", "40", "50", "نص", "6", "EGP"],      // units per carton is not a whole number
                ["كريم", "40", "50", "12", "ولا حاجة", "EGP"],// minimum order is not a whole number
                ["زيت", "40", "50", "12", "6", "جنيه"],       // currency is not a code
            ],
            map);

        Assert.NotEmpty(faults);
        foreach (var fault in faults)
        {
            Assert.NotEqual(ImportFieldLabels.Unknown, ImportFieldLabels.For(fault.Field));
        }

        // The picture batch reports its refusals under "image", and that key is on the same path to the same screen.
        Assert.Equal("الصورة", ImportFieldLabels.For("image"));

        // A key nobody knows is called a field rather than printed.
        Assert.Equal(ImportFieldLabels.Unknown, ImportFieldLabels.For("somethingNew"));
        Assert.Equal(ImportFieldLabels.Unknown, ImportFieldLabels.For(null));
    }
}
