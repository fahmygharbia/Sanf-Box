using SanfBox.Domain.Importing;

namespace SanfBox.Application.Importing;

/// <summary>
/// What reading a PDF produced: the lines it held, whether it had to be read as a picture, and the refusal when it
/// could not be read at all. Nothing here interprets the lines: a header row means the same thing whatever file type
/// carried it.
/// </summary>
public sealed record PdfText(bool Scanned, IReadOnlyList<string> Lines, ImportFault? Refusal)
{
    public static PdfText Refused(string code, string detail) => new(false, [], new ImportFault(code, detail));

    public static PdfText Of(IReadOnlyList<string> lines, bool scanned = false) => new(scanned, lines, null);
}

/// <summary>
/// Where PDF text comes from. The implementation reads the file somewhere other than the API's own process: a PDF is
/// outside input and a parser is the part of the tool most worth containing.
/// </summary>
public interface IPdfTextSource
{
    Task<PdfText> ReadAsync(Stream content, ImportLimits limits, CancellationToken cancellationToken);
}
