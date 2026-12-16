using System.Globalization;
using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;

namespace SanfBox.Infrastructure.Importing;

/// <summary>
/// Turning the lines of a PDF into a sheet. The header is the first line whose pieces mean at least two fields we know,
/// and the way that line was split is the way the rest of the file is split, so a file that separates its columns with
/// two spaces, a tab or a bar imports the same way it reads. A PDF that never shows such a line is refused instead of
/// being imported as one column of prose.
/// </summary>
public static class PdfTableLines
{
    private static readonly char[] Separators = ['\t', '|'];

    public static ImportSheet ToSheet(ImportSource source, IReadOnlyList<string> lines, ImportLimits limits)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(limits);

        for (var index = 0; index < lines.Count; index++)
        {
            var headers = Split(lines[index]);
            if (headers.Count < 2)
            {
                continue;
            }

            var known = headers.Count(header => ImportMapping.FieldOf(header) != ImportField.Unknown);
            if (known < 2)
            {
                continue;
            }

            var rows = new List<IReadOnlyList<string>>();
            foreach (var line in lines.Skip(index + 1))
            {
                if (rows.Count > limits.MaxRows)
                {
                    return ImportSheet.Refused(source, ImportFault.RefusedFile($"الملف فيه أكتر من {limits.MaxRows} صف."));
                }

                var cells = Split(line);
                if (cells.Count == 0)
                {
                    continue;
                }

                // A short line is padded, and a long one keeps what it has: the header decided the width.
                var values = new string[headers.Count];
                for (var cell = 0; cell < headers.Count; cell++)
                {
                    values[cell] = cell < cells.Count ? cells[cell] : string.Empty;
                }

                rows.Add(values);
            }

            return new ImportSheet(source, headers, rows, []);
        }

        return ImportSheet.Refused(source, ImportFault.RefusedFile("مفيش جدول في الـ PDF: مش لاقيين سطر عناوين فيه عمودين معروفين. حوّله XLSX."));
    }

    /// <summary>The pieces of one line: on a tab or a bar, or on two or more spaces, whichever the line actually uses.</summary>
    public static IReadOnlyList<string> Split(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return [];
        }

        if (line.IndexOfAny(Separators) >= 0)
        {
            return line.Split(Separators, StringSplitOptions.TrimEntries).Where(piece => piece.Length > 0).ToList();
        }

        var pieces = new List<string>();
        var current = new System.Text.StringBuilder();
        var spaces = 0;

        foreach (var character in line)
        {
            if (character == ' ')
            {
                spaces++;
                continue;
            }

            if (spaces >= 2 && current.Length > 0)
            {
                pieces.Add(current.ToString());
                current.Clear();
            }
            else if (spaces == 1 && current.Length > 0)
            {
                current.Append(' ');
            }

            spaces = 0;
            current.Append(character);
        }

        if (current.Length > 0)
        {
            pieces.Add(current.ToString());
        }

        return pieces;
    }
}

/// <summary>Grouping the words the OCR read into the lines they sat on, left to right.</summary>
public static class ScanLines
{
    public static IReadOnlyList<string> From(IReadOnlyList<SanfBox.Infrastructure.Images.OcrToken> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        var lines = new List<string>();
        foreach (var line in tokens.GroupBy(token => token.Line).OrderBy(group => group.Min(token => token.Top)))
        {
            var words = line.OrderBy(token => token.Left).Select(token => token.Text.Trim()).Where(word => word.Length > 0);
            var text = string.Join(' ', words);
            if (text.Length > 0)
            {
                lines.Add(text);
            }
        }

        return lines;
    }
}
