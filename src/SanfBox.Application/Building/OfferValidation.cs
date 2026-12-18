namespace SanfBox.Application.Building;

/// <summary>
/// What the automated checks say about one row, before any person looks at it. The plan asks for validation statuses
/// that are produced automatically and for no mandatory manual gate, so this is derived from the row alone: a row with
/// nothing wrong is <see cref="Valid"/> and goes out without anyone touching it, a row with a fixable gap is
/// <see cref="NeedsReview"/>, and a row that must not be published as it stands is <see cref="Rejected"/>.
/// </summary>
public enum ValidationStatus
{
    /// <summary>Nothing is wrong with the row: it needs no person.</summary>
    Valid,

    /// <summary>Something is missing or uncertain. The row is useful and a person may improve it.</summary>
    NeedsReview,

    /// <summary>The row must not be published: its source withdrew it, or a person suppressed it.</summary>
    Rejected,
}

/// <summary>
/// One row's status and the reasons for it. The reasons are the same ones the quality report counts, so a row cannot be
/// "ready" in one place and "needs review" in another: both read <see cref="RowQuality.Problems"/>.
/// </summary>
public sealed record OfferValidation(ValidationStatus Status, IReadOnlyList<RowProblem> Reasons)
{
    /// <summary>
    /// The status of one row. <paramref name="withdrawn"/> covers the source side - the post was deleted, hidden, or the
    /// supplier withdrew the offer - and <paramref name="suppressed"/> is a person's decision; either one rejects the
    /// row whatever its fields say, because publishing a withdrawn price is the one error that costs money.
    /// </summary>
    public static OfferValidation Of(RowQuality row, bool withdrawn = false, bool suppressed = false)
    {
        ArgumentNullException.ThrowIfNull(row);

        var reasons = row.Problems;

        if (withdrawn || suppressed)
        {
            var why = new List<RowProblem>(reasons);
            if (!why.Contains(RowProblem.NeedsReview))
            {
                why.Add(RowProblem.NeedsReview);
            }

            return new OfferValidation(ValidationStatus.Rejected, why);
        }

        return reasons.Count == 0
            ? new OfferValidation(ValidationStatus.Valid, reasons)
            : new OfferValidation(ValidationStatus.NeedsReview, reasons);
    }

    /// <summary>True when the row may be published without a person touching it.</summary>
    public bool Publishes => Status == ValidationStatus.Valid;

    /// <summary>What the row's status is in words a screen can show, in the product's own language.</summary>
    public string Sentence => Status switch
    {
        ValidationStatus.Valid => "جاهز للنشر",
        ValidationStatus.NeedsReview => "يحتاج مراجعة: " + string.Join("، ", Reasons.Select(Say)),
        _ => "مرفوض: لا يُنشر كما هو",
    };

    private static string Say(RowProblem problem) => problem switch
    {
        RowProblem.NoName => "بلا اسم",
        RowProblem.NoPrice => "بلا سعر",
        RowProblem.NoSku => "بلا كود",
        RowProblem.NoUnitsPerCarton => "بلا عدد في الكرتونة",
        RowProblem.TextOnly => "من النص فقط",
        RowProblem.NeedsReview => "قيمة غير مؤكدة",
        RowProblem.Withdrawn => "اتسحب من المصدر",
        _ => problem.ToString(),
    };
}
