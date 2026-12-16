using System.Text;
using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;

namespace SanfBox.Infrastructure.Importing;

/// <summary>
/// Reads a delimited text file the way a spreadsheet writes one: quoted fields with doubled quotes inside them, CRLF or
/// LF, a byte-order mark, and the delimiter the file actually uses rather than the one we assume. A semicolon file from
/// a machine set to a comma decimal separator is common enough that guessing the delimiter from the header line is
/// worth doing; the guess is made once, on the first line, and the rest of the file follows it.
/// </summary>
public sealed class CsvImportReader : IImportSheetReader
{
    public ImportSource Source => ImportSource.Csv;

    public async Task<ImportSheet> ReadAsync(Stream content, string fileName, ImportLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);

        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);

        if (buffer.Length > limits.MaxBytes)
        {
            return ImportSheet.Refused(Source, ImportFault.RefusedFile($"الملف أكبر من الحد المسموح ({limits.MaxBytes / (1024 * 1024)} ميجابايت)."));
        }

        var text = Decode(buffer.ToArray());
        var rows = Parse(text, limits, out var faults);
        if (rows.Count == 0)
        {
            return new ImportSheet(Source, [], [], faults.Count > 0 ? faults : [ImportFault.RefusedFile("الملف فاضي.")]);
        }

        var headers = rows[0].Select(header => header.Trim()).ToList();
        var data = rows.Skip(1).ToList();
        return new ImportSheet(Source, headers, data, faults);
    }

    private static string Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>Every row of the file, with the delimiter decided from its first line.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Parse(string text, ImportLimits limits, out IReadOnlyList<ImportFault> faults)
    {
        var problems = new List<ImportFault>();
        faults = problems;

        var rows = new List<IReadOnlyList<string>>();
        if (string.IsNullOrEmpty(text))
        {
            return rows;
        }

        var delimiter = Sniff(text);
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        var index = 0;

        // A leading "sep=," line is how some spreadsheet exports name their own delimiter.
        if (text.StartsWith("sep=", StringComparison.OrdinalIgnoreCase))
        {
            var newline = text.IndexOf('\n');
            if (newline >= 0 && newline < 16)
            {
                index = newline + 1;
            }
        }

        for (; index < text.Length; index++)
        {
            var character = text[index];

            if (quoted)
            {
                if (character == '"')
                {
                    if (index + 1 < text.Length && text[index + 1] == '"')
                    {
                        cell.Append('"');
                        index++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    cell.Append(character);
                }

                continue;
            }

            if (character == '"' && cell.Length == 0)
            {
                quoted = true;
                continue;
            }

            if (character == delimiter)
            {
                row.Add(cell.ToString());
                cell.Clear();
                continue;
            }

            if (character == '\r')
            {
                continue;
            }

            if (character == '\n')
            {
                row.Add(cell.ToString());
                cell.Clear();
                if (row.Count > limits.MaxColumns)
                {
                    problems.Add(ImportFault.RefusedFile($"السطر {rows.Count + 1} فيه أكتر من {limits.MaxColumns} عمود."));
                    return [];
                }

                rows.Add(row);
                row = [];
                if (rows.Count > limits.MaxRows + 1)
                {
                    problems.Add(ImportFault.RefusedFile($"الملف فيه أكتر من {limits.MaxRows} صف. قسّمه على ملفات أصغر."));
                    return [];
                }

                continue;
            }

            cell.Append(character);

            if (cell.Length > limits.MaxCellChars)
            {
                problems.Add(ImportFault.RefusedFile($"فيه خلية أطول من {limits.MaxCellChars} حرف، والملف مش مقروء كجدول."));
                return [];
            }
        }

        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add(row);
        }

        return rows;
    }

    /// <summary>The delimiter with the most occurrences in the first line, defaulting to a comma.</summary>
    private static char Sniff(string text)
    {
        var newline = text.IndexOf('\n');
        var first = newline >= 0 ? text[..newline] : text;

        var best = ',';
        var bestCount = first.Count(character => character == ',');

        foreach (var candidate in new[] { ';', '\t' })
        {
            var count = first.Count(character => character == candidate);
            if (count > bestCount)
            {
                best = candidate;
                bestCount = count;
            }
        }

        return best;
    }
}
