using SanfBox.Application.Ports;
using SanfBox.Infrastructure.Images;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The plan asks for a reproducible local-versus-alternative OCR benchmark. A benchmark is only worth having if its
/// arithmetic is right, so the scoring is tested on its own: what counts as stated, what counts as right, and what a
/// nearly-right name costs.
/// </summary>
public sealed class OcrBenchmarkTests
{
    private static readonly BenchmarkCase[] Cases =
    [
        new("a.jpg", "شامبو بزيت الارجان", "S-40", "40"),
        new("b.jpg", "بلسم", "S-41", "45"),
        new("c.jpg", null, null, null),
    ];

    [Fact]
    public void APerfectReadingScoresEveryStatedField()
    {
        var result = OcrBenchmark.Score(
            "stub",
            Cases,
            [
                new ProductImageReading { Name = "شامبو بزيت الارجان", Sku = "S-40", Text = "40" },
                new ProductImageReading { Name = "بلسم", Sku = "S-41", CornerNumber = 45 },
                new ProductImageReading(),
            ],
            TimeSpan.FromSeconds(3));

        Assert.Equal("2/2", Cell(result, 0));
        Assert.Equal("2/2", Cell(result, 1));
        Assert.Equal("2/2", Cell(result, 2));
        Assert.Equal(0d, result.NameErrorRate);
    }

    [Fact]
    public void AFieldTheImageDoesNotStateIsNotCountedAsAWrongAnswer()
    {
        // The third image states nothing, so nothing about it can be wrong: an engine is not penalised for not
        // inventing a value, and the denominators say 2 rather than 3.
        var result = OcrBenchmark.Score(
            "stub",
            Cases,
            [new ProductImageReading { Name = "شامبو بزيت الارجان", Sku = "S-40", Text = "40" }, new ProductImageReading(), new ProductImageReading()],
            TimeSpan.FromSeconds(1));

        Assert.Equal(2, result.Fields[0].Stated);
        Assert.Equal(1, result.Fields[0].Exact);
    }

    [Fact]
    public void ANearlyRightNameIsNotARightName()
    {
        var result = OcrBenchmark.Score(
            "stub",
            [new BenchmarkCase("a.jpg", "شامبو", "S-40", "40")],
            [new ProductImageReading { Name = "شامب", Sku = "S-40", Text = "40" }],
            TimeSpan.FromSeconds(1));

        Assert.Equal("0/1", Cell(result, 0));
        Assert.True(result.NameErrorRate > 0d, "a name missing a letter is not a name read right");
        Assert.Equal("1/1", Cell(result, 1));
    }

    [Fact]
    public void APriceWrittenInArabicDigitsIsStillTheSamePrice()
    {
        var result = OcrBenchmark.Score(
            "stub",
            [new BenchmarkCase("a.jpg", "شامبو", "S-40", "٤٠")],
            [new ProductImageReading { Name = "شامبو", Sku = "S-40", CornerNumber = 40 }],
            TimeSpan.FromSeconds(1));

        Assert.Equal("1/1", Cell(result, 2));
    }

    [Fact]
    public void AnOverlongWrongNameCostsMoreThanItsExtraCharacters()
    {
        // Five expected characters against eight emitted ones: three wrong, which is 60 % of the reference. Dividing by
        // the longer string would have said 37 % and let a reader that emits garbage look better than it is.
        Assert.Equal(0.6, OcrBenchmark.ErrorRate("شامبو", "شامبوووو"), 3);
    }

    [Fact]
    public void AReaderThatInventsTextScoresAboveOne()
    {
        Assert.True(OcrBenchmark.ErrorRate("اب", "ابجد هوز") > 1d, "a rate above 1 is the honest answer for invented text");
    }

    [Theory]
    [InlineData("{\"images\":[{\"file\":\"a.jpg\",\"price\":40}]}", "price")]
    [InlineData("{\"images\":[{\"file\":\"a.jpg\",\"name\":true}]}", "name")]
    [InlineData("{\"images\":[{\"file\":\"a.jpg\",\"sku\":[\"S-40\"]}]}", "sku")]
    public void AFieldPresentWithTheWrongTypeFailsTheManifestInsteadOfShrinkingIt(string json, string field)
    {
        // A numeric price is a typo, and reading it as "not stated" would drop the field from the denominator: the
        // benchmark would quietly measure less and look better.
        var error = Assert.Throws<System.Text.Json.JsonException>(() => OcrBenchmark.Manifest(json));
        Assert.Contains(field, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheManifestIsTheShapeTheCommandDocuments()
    {
        var cases = OcrBenchmark.Manifest("{\"images\":[{\"file\":\"a.jpg\",\"name\":\"شامبو\",\"sku\":\"S-40\",\"price\":\"40\"}]}");

        var only = Assert.Single(cases);
        Assert.Equal("a.jpg", only.File);
        Assert.Equal("S-40", only.Sku);
    }

    [Fact]
    public void TheTableSaysHowManyAndHowLong()
    {
        var result = OcrBenchmark.Score(
            "engine-a",
            [new BenchmarkCase("a.jpg", "شامبو", "S-40", "40")],
            [new ProductImageReading { Name = "شامبو", Sku = "S-40", Text = "40" }],
            TimeSpan.FromSeconds(2));

        var table = OcrBenchmark.Table([result]);

        Assert.Contains("engine-a", table, StringComparison.Ordinal);
        Assert.Contains("2.00", table, StringComparison.Ordinal);
    }

    [Fact]
    public void TheErrorRateIsZeroForTheSameTextAndOneForNothingInCommon()
    {
        Assert.Equal(0d, OcrBenchmark.ErrorRate("شامبو", "شامبو"));
        Assert.Equal(1d, OcrBenchmark.ErrorRate("شامبو", string.Empty));
    }

    private static string Cell(BenchmarkResult result, int field) =>
        result.Fields[field].Stated == 0
            ? "—"
            : result.Fields[field].Exact + "/" + result.Fields[field].Stated;
}
