using SanfBox.Domain.Catalogue;

namespace SanfBox.Application.Building;

/// <summary>Why one row cannot be trusted as it stands. One reason per row is not enough: a row can be missing a name
/// and a price at the same time, and the person fixing it needs both.</summary>
public enum RowProblem
{
    /// <summary>The row has no name, so nothing on a shelf can be identified by it.</summary>
    NoName,

    /// <summary>The row has no price of any kind.</summary>
    NoPrice,

    /// <summary>The row has no code, so two similar products cannot be told apart.</summary>
    NoSku,

    /// <summary>Nothing in the post said how many are in a carton.</summary>
    NoUnitsPerCarton,

    /// <summary>Nothing read the picture, and the row rests on the text alone.</summary>
    TextOnly,

    /// <summary>A person has to look at this row before it is published.</summary>
    NeedsReview,

    /// <summary>The source no longer carries it: the post was deleted, hidden, or the offer was withdrawn.</summary>
    Withdrawn,
}

/// <summary>One row and what is wrong with it, in the order the rows appear in the pack.</summary>
public sealed record RowQuality(int Position, string? Name, DataStatus Status, IReadOnlyList<RowProblem> Problems)
{
    /// <summary>True when nothing is wrong with the row.</summary>
    public bool Clean => Problems.Count == 0;
}

/// <summary>
/// The quality of a built pack, counted rather than described: how many rows are ready, how many need a person, and for
/// each row the reasons. The plan asks for pilot package quality reports with real denominators, and a denominator is
/// only real if it is counted from the pack that was built rather than from a sample somebody chose afterwards.
///
/// It deliberately reports what is missing rather than scoring it. A number out of ten invites tuning the number; a list
/// of what is absent is something a person can go and fix.
/// </summary>
public sealed record PackQualityReport(
    int Rows,
    int Ready,
    int NeedsReview,
    int WithoutName,
    int WithoutPrice,
    int WithoutSku,
    int WithoutUnitsPerCarton,
    IReadOnlyList<RowQuality> Rows_)
{
    /// <summary>The share of rows that are ready to publish, over the rows that exist. Zero rows is zero, not one.</summary>
    public double ReadyShare => Rows == 0 ? 0d : (double)Ready / Rows;

    public static PackQualityReport Of(SanfBoxDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);

        var rows = new List<RowQuality>(document.Products.Count);
        foreach (var product in document.Products)
        {
            var problems = new List<RowProblem>(4);

            if (string.IsNullOrWhiteSpace(product.Name))
            {
                problems.Add(RowProblem.NoName);
            }

            if (product.UnitPrice is null && product.CartonPrice is null)
            {
                problems.Add(RowProblem.NoPrice);
            }

            if (string.IsNullOrWhiteSpace(product.Sku))
            {
                problems.Add(RowProblem.NoSku);
            }

            if (product.UnitsPerCarton is null)
            {
                problems.Add(RowProblem.NoUnitsPerCarton);
            }

            if (product.Status == DataStatus.Text)
            {
                problems.Add(RowProblem.TextOnly);
            }

            if (product.Status == DataStatus.NeedsReview)
            {
                problems.Add(RowProblem.NeedsReview);
            }

            rows.Add(new RowQuality(product.Position, product.Name, product.Status, problems));
        }

        return new PackQualityReport(
            document.Products.Count,
            rows.Count(row => row.Clean),
            rows.Count(row => row.Problems.Contains(RowProblem.NeedsReview)),
            rows.Count(row => row.Problems.Contains(RowProblem.NoName)),
            rows.Count(row => row.Problems.Contains(RowProblem.NoPrice)),
            rows.Count(row => row.Problems.Contains(RowProblem.NoSku)),
            rows.Count(row => row.Problems.Contains(RowProblem.NoUnitsPerCarton)),
            rows);
    }

    /// <summary>The report as lines a person reads, one per fact, with the share last so it cannot be quoted alone.</summary>
    public IReadOnlyList<string> Lines()
    {
        static string Share(int part, int whole) =>
            (whole == 0 ? 0d : (double)part / whole).ToString("P0", System.Globalization.CultureInfo.InvariantCulture);

        return
        [
            "الصفوف: " + Rows.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "جاهزة: " + Ready.ToString(System.Globalization.CultureInfo.InvariantCulture) + " (" + Share(Ready, Rows) + ")",
            "محتاجة مراجعة: " + NeedsReview.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "من غير اسم: " + WithoutName.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "من غير سعر: " + WithoutPrice.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "من غير كود: " + WithoutSku.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "من غير عدد في الكرتونة: " + WithoutUnitsPerCarton.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ];
    }
}
