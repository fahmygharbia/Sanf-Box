using System.Globalization;

namespace SanfBox.Domain.Importing;

/// <summary>
/// Reading a file's headers into fields. Arabic and English aliases are both first class, and the rules are written
/// down here rather than in a reader so every file type maps the same way: one header that means one field is a
/// mapping, two headers that mean the same field are an ambiguity the file has to settle, and a header nobody knows is
/// reported and ignored rather than guessed at.
/// </summary>
public static class ImportMapping
{
    // The words a header can be written with, before normalisation. The keys are normalised once below, with the same
    // function a header goes through, so "units per carton" and "UnitsPerCarton" cannot end up as two different keys.
    private static readonly (string Header, ImportField Field)[] Written =
    {
        ("name", ImportField.Title),
        ("product", ImportField.Title),
        ("product name", ImportField.Title),
        ("title", ImportField.Title),
        ("الاسم", ImportField.Title),
        ("اسم المنتج", ImportField.Title),
        ("المنتج", ImportField.Title),
        ("الصنف", ImportField.Title),

        ("sku", ImportField.Sku),
        ("code", ImportField.Sku),
        ("product code", ImportField.Sku),
        ("الكود", ImportField.Sku),
        ("كود", ImportField.Sku),
        ("كود المنتج", ImportField.Sku),

        ("category", ImportField.Category),
        ("section", ImportField.Category),
        ("التصنيف", ImportField.Category),
        ("القسم", ImportField.Category),

        ("price", ImportField.UnitPrice),
        ("unit price", ImportField.UnitPrice),
        ("السعر", ImportField.UnitPrice),
        ("سعر", ImportField.UnitPrice),
        ("سعر الوحدة", ImportField.UnitPrice),

        ("carton price", ImportField.CartonPrice),
        ("سعر الكرتونة", ImportField.CartonPrice),
        ("سعر الكرتون", ImportField.CartonPrice),

        ("currency", ImportField.Currency),
        ("العملة", ImportField.Currency),

        ("unit", ImportField.Unit),
        ("الوحدة", ImportField.Unit),

        ("units per carton", ImportField.UnitsPerCarton),
        ("عدد في الكرتونة", ImportField.UnitsPerCarton),
        ("العدد في الكرتونة", ImportField.UnitsPerCarton),

        ("minimum", ImportField.MinimumOrder),
        ("min order", ImportField.MinimumOrder),
        ("أقل كمية", ImportField.MinimumOrder),
        ("الحد الأدنى", ImportField.MinimumOrder),

        ("image", ImportField.ImageReference),
        ("image url", ImportField.ImageReference),
        ("الصورة", ImportField.ImageReference),
        ("رابط الصورة", ImportField.ImageReference),
    };

    private static readonly Dictionary<string, ImportField> Aliases = Written.ToDictionary(
        alias => Normalise(alias.Header),
        alias => alias.Field,
        StringComparer.Ordinal);

    /// <summary>The field a header means, or <see cref="ImportField.Unknown"/> when it means nothing we know.</summary>
    public static ImportField FieldOf(string? header)
    {
        var normalised = Normalise(header);
        return normalised.Length > 0 && Aliases.TryGetValue(normalised, out var field) ? field : ImportField.Unknown;
    }

    /// <summary>
    /// Maps the headers of a file. Two columns that mean the same field leave that field unmapped and report it: picking
    /// one of them silently is how a file with a duplicated price column becomes a wrong price.
    /// </summary>
    public static ColumnMap Map(IReadOnlyList<string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);

        var columns = new List<ColumnMapping>();
        var faults = new List<ImportFault>();

        for (var index = 0; index < headers.Count; index++)
        {
            var header = headers[index];
            var field = FieldOf(header);
            if (field == ImportField.Unknown)
            {
                // Every column of the file keeps its place, so a column index is always the index in the file.
                columns.Add(new ColumnMapping(index, header, ImportField.Unknown));
                if (!string.IsNullOrWhiteSpace(header))
                {
                    faults.Add(ImportFault.UnknownHeader(header));
                }

                continue;
            }

            if (columns.Any(column => column.Field == field))
            {
                // Both columns are reported and the field is dropped, so neither of them is used.
                var already = columns.First(column => column.Field == field);
                faults.Add(ImportFault.AmbiguousHeader(header, field));
                columns.Remove(already);
                columns.Add(already with { Field = ImportField.Unknown });
                columns.Add(new ColumnMapping(index, header, ImportField.Unknown));
                continue;
            }

            columns.Add(new ColumnMapping(index, header, field));
        }

        return new ColumnMap(columns, faults);
    }

    /// <summary>Lower case, trimmed, with the spacing and the Arabic diacritics that differ between files removed.</summary>
    private static string Normalise(string? header)
    {
        if (string.IsNullOrWhiteSpace(header))
        {
            return string.Empty;
        }

        var builder = new System.Text.StringBuilder(header.Length);
        foreach (var character in header.Trim().ToLower(CultureInfo.InvariantCulture))
        {
            // A zero-width joiner or a tatweel is decoration in Arabic text and never part of a header's meaning.
            if (character is '\u0640' or '\u200c' or '\u200f' or '\u200e' || char.IsWhiteSpace(character))
            {
                continue;
            }

            builder.Append(character);
        }

        return builder.ToString();
    }
}
