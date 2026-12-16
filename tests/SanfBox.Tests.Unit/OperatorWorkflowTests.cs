using SanfBox.Application.Building;
using SanfBox.Domain.Catalogue;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;

namespace SanfBox.Tests.Unit;

/// <summary>
/// SP-009's optional human step: an automated status for every row, and a person able to correct, suppress or approve
/// one with a reason and a history. The plan is explicit that none of it may become a mandatory gate, so a row with
/// nothing wrong is valid with nobody in the loop, and the tests say so before they test the overrides.
/// </summary>
public sealed class OperatorWorkflowTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 16, 22, 0, 0, TimeSpan.Zero);

    private static ProductEntry Row(string? name = "شامبو بزيت الارجان", string? sku = "FJ-6530", int? units = 12, Money? price = null) =>
        new()
        {
            Position = 1,
            Post = new ChannelPost(
                ChannelHandle.TryCreate("jokergomla", out var handle, out _) ? handle : throw new InvalidOperationException(),
                7,
                At,
                "شامبو بزيت الارجان",
                []),
            Name = name,
            Sku = sku,
            UnitsPerCarton = units,
            UnitPrice = price ?? new Money(240m, "EGP"),
            Status = DataStatus.Text,
        };

    private static RowQuality Clean() => new(1, "شامبو", DataStatus.Text, []);

    [Fact]
    public void ACleanRowIsValidAndNeedsNobody()
    {
        var validation = OfferValidation.Of(Clean());

        Assert.Equal(ValidationStatus.Valid, validation.Status);
        Assert.True(validation.Publishes);
        Assert.Empty(validation.Reasons);
    }

    [Fact]
    public void ARowWithAProblemSaysWhichProblem()
    {
        var row = new RowQuality(1, null, DataStatus.ImageOnly, [RowProblem.NoName, RowProblem.NoPrice]);

        var validation = OfferValidation.Of(row);

        Assert.Equal(ValidationStatus.NeedsReview, validation.Status);
        Assert.False(validation.Publishes);
        Assert.Equal([RowProblem.NoName, RowProblem.NoPrice], validation.Reasons);
        // The screen's sentence names the reasons rather than only the status.
        Assert.Contains("بلا اسم", validation.Sentence, StringComparison.Ordinal);
        Assert.Contains("بلا سعر", validation.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void ASuppressedOrWithdrawnRowIsRejectedEvenWhenItsFieldsArePerfect()
    {
        var suppressed = OfferValidation.Of(Clean(), suppressed: true);
        var withdrawn = OfferValidation.Of(Clean(), withdrawn: true);

        Assert.Equal(ValidationStatus.Rejected, suppressed.Status);
        Assert.Equal(ValidationStatus.Rejected, withdrawn.Status);
        Assert.False(suppressed.Publishes);
        Assert.False(withdrawn.Publishes);
    }

    [Fact]
    public void AnOverrideWithoutAReasonIsRefused()
    {
        var ledger = new OperatorLedger();

        Assert.Throws<ArgumentException>(() => ledger.Record(new OperatorAction("row-1", OperatorActionKind.Suppress, "fahmy", At, "  ")));
        Assert.Throws<ArgumentException>(() => ledger.Record(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At, "الصورة غلط", Field: "Name")));
        Assert.Throws<ArgumentException>(() => ledger.Record(new OperatorAction(" ", OperatorActionKind.Approve, "fahmy", At, "checked")));
        Assert.Throws<ArgumentException>(() => ledger.Record(new OperatorAction("row-1", OperatorActionKind.Approve, "", At, "checked")));
        Assert.Empty(ledger.Actions);
    }

    [Fact]
    public void TheHistoryIsKeptAndTheLatestDecisionWins()
    {
        var ledger = new OperatorLedger()
            .Record(new OperatorAction("row-1", OperatorActionKind.Suppress, "fahmy", At, "مكرر"))
            .Record(new OperatorAction("row-1", OperatorActionKind.Restore, "fahmy", At.AddMinutes(5), "مش مكرر"))
            .Record(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At.AddMinutes(6), "السعر اتغير", Field: "UnitPrice", OldValue: "240 EGP", NewValue: "260 EGP"))
            .Record(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At.AddMinutes(7), "تصحيح تاني", Field: "UnitPrice", OldValue: "260 EGP", NewValue: "275 EGP"));

        var state = ledger.For("row-1");

        Assert.False(state.Suppressed);
        Assert.Equal("275 EGP", state.Corrections["UnitPrice"]);
        // All four stay: "why is this price 275" is answered by the chain, not by the last line of it.
        Assert.Equal(4, ledger.HistoryOf("row-1").Count);
        // A different row is untouched by any of it.
        Assert.False(ledger.For("row-2").Suppressed);
        Assert.Empty(ledger.For("row-2").Corrections);
    }

    [Fact]
    public void ACorrectionIsAppliedAndTheReadingItReplacedStaysInTheHistory()
    {
        var row = Row(units: 12);
        var ledger = new OperatorLedger()
            .Record(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At, "الكرتونة 24 مش 12", Field: "UnitsPerCarton", OldValue: "12", NewValue: "24"));

        var (corrected, refused) = OperatorCorrections.Apply(row, ledger.For("row-1"));

        Assert.Empty(refused);
        Assert.Equal(24, corrected.UnitsPerCarton);
        Assert.Equal(FieldSource.Manual, corrected.UnitsPerCartonSource);
        Assert.Equal("12", ledger.HistoryOf("row-1")[0].OldValue);
    }

    [Fact]
    public void AValueThatDoesNotFitItsFieldIsRefusedRatherThanWrittenAsText()
    {
        var row = Row();
        var ledger = new OperatorLedger()
            .Record(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At, "تقريبًا 12", Field: "UnitsPerCarton", NewValue: "تقريبًا 12"))
            .Record(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At, "سعر بلا عملة", Field: "UnitPrice", NewValue: "240"))
            .Record(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At, "حقل مخترع", Field: "Weight", NewValue: "5"));

        var (corrected, refused) = OperatorCorrections.Apply(row, ledger.For("row-1"));

        Assert.Equal(3, refused.Count);
        Assert.Contains(refused, refusal => refusal.Field == "UnitsPerCarton");
        Assert.Contains(refused, refusal => refusal.Field == "UnitPrice");
        Assert.Contains(refused, refusal => refusal.Field == "Weight");
        // Nothing landed: the row is exactly what it was, so a refused correction cannot quietly change a pack.
        Assert.Equal(row.UnitsPerCarton, corrected.UnitsPerCarton);
        Assert.Equal(row.UnitPrice, corrected.UnitPrice);
    }

    [Fact]
    public void APriceCorrectionNeedsACurrencyAndKeepsBoth()
    {
        var row = Row(price: new Money(240m, "EGP"));
        var ledger = new OperatorLedger()
            .Record(new OperatorAction("row-1", OperatorActionKind.Correct, "fahmy", At, "سعر الجمله اتغير", Field: "UnitPrice", NewValue: "٢٦٠ ج.م"));

        var (corrected, refused) = OperatorCorrections.Apply(row, ledger.For("row-1"));

        Assert.Empty(refused);
        Assert.Equal(260m, corrected.UnitPrice!.Value.Amount);
        Assert.Equal("EGP", corrected.UnitPrice!.Value.Currency);
    }
}
