namespace SanfBox.Domain.Importing;

/// <summary>Where an import came from. A direct file is first class: no channel or link is needed to use the tool.</summary>
public enum ImportSource
{
    Csv,
    Xlsx,
    Docx,
    Pdf,
    Image,
    Manual,
}

/// <summary>What a column of the file means. Unknown columns are kept as unknown, never guessed into a field.</summary>
public enum ImportField
{
    Title,
    Sku,
    Category,
    UnitPrice,
    CartonPrice,
    Currency,
    Unit,
    UnitsPerCarton,
    MinimumOrder,
    ImageReference,
    Unknown,
}

/// <summary>One problem with the file as a whole, before any row is read.</summary>
public sealed record ImportFault(string Code, string Detail)
{
    public static ImportFault AmbiguousHeader(string column, ImportField field) =>
        new("ambiguous-header", $"العمود «{column}» بيشير لنفس الحقل «{field}» زي عمود تاني، فمش هنختار واحد منهم.");

    public static ImportFault UnknownHeader(string column) =>
        new("unknown-header", $"العمود «{column}» مش معروف، وهنتجاهله بدل ما نخمّن معناه.");

    public static ImportFault FormulaWithoutValue(string cell) =>
        new("formula-without-value", $"الخلية «{cell}» فيها معادلة من غير قيمة محفوظة. إحنا مش بننفّذ معادلات، فمحتاجين القيمة.");

    public static ImportFault RefusedFile(string detail) => new("refused-file", detail);
}

/// <summary>One problem with one row or one field of it. A row with a fault is not imported; the rest still are.</summary>
public sealed record ImportRowFault(int Row, string Field, string Code, string Detail);

/// <summary>A column of the file, what it means, and where it sits.</summary>
public sealed record ColumnMapping(int Index, string Header, ImportField Field);

/// <summary>
/// The mapping of one file: which column is which field, plus the faults the mapping itself has. A file with an
/// ambiguous header is still readable - the ambiguity is reported and the fields it could not settle are left out,
/// rather than one of the two columns being picked silently.
/// </summary>
public sealed record ColumnMap(IReadOnlyList<ColumnMapping> Columns, IReadOnlyList<ImportFault> Faults)
{
    /// <summary>The index of the one column that means this field, or null when none does or two do.</summary>
    public int? IndexOf(ImportField field)
    {
        var matches = Columns.Where(column => column.Field == field).Select(column => column.Index).ToList();
        return matches.Count == 1 ? matches[0] : null;
    }

    public bool HasField(ImportField field) => IndexOf(field) is not null;
}
