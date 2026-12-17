using System.Globalization;

namespace SanfBox.Domain.Importing;

/// <summary>One row of a file that passed validation, as the catalogue would take it.</summary>
public sealed record ImportDraft(
    int Row,
    string Title,
    string? Sku,
    string? Category,
    decimal? UnitPrice,
    decimal? CartonPrice,
    string? Currency,
    string? Unit,
    int? UnitsPerCarton,
    /// <summary>The minimum order the row stated, or null when the cell was empty or the file had no column for it.</summary>
    int? MinimumOrder,
    string? ImageReference);

/// <summary>What reading a file produced: the mapping, the rows that passed, and every fault with its row and field.</summary>
public sealed record ImportPreview(
    string Digest,
    ImportSource Source,
    string FileName,
    ColumnMap Map,
    IReadOnlyList<ImportDraft> Rows,
    IReadOnlyList<ImportRowFault> RowFaults,
    IReadOnlyList<ImportFault> Faults)
{
    /// <summary>True when nothing in the file stopped it: the mapping is clean and every row was read.</summary>
    public bool IsClean => Faults.Count == 0 && RowFaults.Count == 0;
}

/// <summary>
/// Turning a file's rows into drafts, and saying exactly what was wrong with the ones that did not make it. A row with
/// a fault is reported and left out; the rest of the file is still imported. Numbers are read with Arabic-Indic digits
/// accepted, because a supplier's file may well use them, and nothing is ever invented for a field the file omits.
/// </summary>
public static class ImportValidator
{
    /// <summary>The digest a repeated upload is recognised by: the same bytes are the same import.</summary>
    public static string DigestOf(ReadOnlySpan<byte> content) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content));

    public static (IReadOnlyList<ImportDraft> Rows, IReadOnlyList<ImportRowFault> Faults) Read(
        IReadOnlyList<IReadOnlyList<string>> rows,
        ColumnMap map)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(map);

        var drafts = new List<ImportDraft>();
        var faults = new List<ImportRowFault>();

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var number = index + 2; // one for the header, one because a person counts rows from one

            if (row.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var title = Text(row, map, ImportField.Title);
            if (string.IsNullOrWhiteSpace(title))
            {
                faults.Add(new ImportRowFault(number, "title", "missing-title", "الصف مفيهوش اسم منتج."));
                continue;
            }

            var rowFaults = new List<ImportRowFault>();

            var unitPrice = Number(row, map, ImportField.UnitPrice, number, "unitPrice", rowFaults);
            var cartonPrice = Number(row, map, ImportField.CartonPrice, number, "cartonPrice", rowFaults);
            var unitsPerCarton = Whole(row, map, ImportField.UnitsPerCarton, number, "unitsPerCarton", rowFaults);
            var minimum = Whole(row, map, ImportField.MinimumOrder, number, "minimumOrder", rowFaults);

            var currency = Text(row, map, ImportField.Currency);
            if (currency is not null && (currency.Length != 3 || !currency.All(character => character is >= 'A' and <= 'Z' || character is >= 'a' and <= 'z')))
            {
                rowFaults.Add(new ImportRowFault(number, "currency", "bad-currency", "العملة لازم تكون تلات حروف، زي EGP."));
                currency = null;
            }

            if (rowFaults.Count > 0)
            {
                faults.AddRange(rowFaults);
                continue;
            }

            drafts.Add(new ImportDraft(
                number,
                title!.Trim(),
                Text(row, map, ImportField.Sku),
                Text(row, map, ImportField.Category),
                unitPrice,
                cartonPrice,
                currency?.ToUpperInvariant(),
                Text(row, map, ImportField.Unit),
                unitsPerCarton,
                minimum ?? 1,
                Text(row, map, ImportField.ImageReference)));
        }

        return (drafts, faults);
    }

    private static string? Text(IReadOnlyList<string> row, ColumnMap map, ImportField field)
    {
        if (map.IndexOf(field) is not { } index || index >= row.Count)
        {
            return null;
        }

        var value = row[index]?.Trim();
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static decimal? Number(
        IReadOnlyList<string> row,
        ColumnMap map,
        ImportField field,
        int number,
        string fieldName,
        List<ImportRowFault> faults)
    {
        var text = Text(row, map, field);
        if (text is null)
        {
            return null;
        }

        if (!TryDecimal(text, out var value))
        {
            faults.Add(new ImportRowFault(number, fieldName, "bad-number", $"«{text}» مش رقم."));
            return null;
        }

        if (value < 0)
        {
            faults.Add(new ImportRowFault(number, fieldName, "negative-number", "الرقم بالسالب."));
            return null;
        }

        return value;
    }

    private static int? Whole(
        IReadOnlyList<string> row,
        ColumnMap map,
        ImportField field,
        int number,
        string fieldName,
        List<ImportRowFault> faults)
    {
        var text = Text(row, map, field);
        if (text is null)
        {
            return null;
        }

        if (!TryDecimal(text, out var value) || value != decimal.Truncate(value) || value < 1 || value > int.MaxValue)
        {
            faults.Add(new ImportRowFault(number, fieldName, "bad-whole-number", $"«{text}» مش عدد صحيح أكبر من صفر."));
            return null;
        }

        return (int)value;
    }

    /// <summary>Reads a number the way a supplier writes one: Arabic-Indic digits, a comma as a thousands mark, a dot.</summary>
    public static bool TryDecimal(string? text, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var builder = new System.Text.StringBuilder(text.Length);
        foreach (var character in text.Trim())
        {
            if (character is >= '\u0660' and <= '\u0669')
            {
                builder.Append((char)('0' + (character - '\u0660')));
            }
            else if (character is >= '\u06f0' and <= '\u06f9')
            {
                builder.Append((char)('0' + (character - '\u06f0')));
            }
            else if (character is ',' or '\u066c' or ' ' or '\u00a0')
            {
                continue;
            }
            else
            {
                builder.Append(character);
            }
        }

        return decimal.TryParse(builder.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }
}
