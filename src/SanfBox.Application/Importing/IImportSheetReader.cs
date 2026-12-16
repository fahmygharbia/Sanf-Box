using SanfBox.Domain.Importing;

namespace SanfBox.Application.Importing;

/// <summary>
/// What a reader produced: the header row, the data rows exactly as the file wrote them, and whatever the file itself
/// was wrong about. A reader never maps headers, never parses a number and never decides a row is good: that is one
/// rule set for every file type, so a CSV and a spreadsheet with the same columns import the same way.
/// </summary>
public sealed record ImportSheet(
    ImportSource Source,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    IReadOnlyList<ImportFault> Faults)
{
    public static ImportSheet Refused(ImportSource source, ImportFault refusal) => new(source, [], [], [refusal]);
}

/// <summary>One reader per kind of file. It opens the bytes it is given and nothing else.</summary>
public interface IImportSheetReader
{
    ImportSource Source { get; }

    Task<ImportSheet> ReadAsync(Stream content, string fileName, ImportLimits limits, CancellationToken cancellationToken);
}
