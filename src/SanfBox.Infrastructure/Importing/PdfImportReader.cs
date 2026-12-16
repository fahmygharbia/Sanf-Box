using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;

namespace SanfBox.Infrastructure.Importing;

/// <summary>
/// Reads a supplier's PDF. The text itself is read by <see cref="IPdfTextSource"/>, which is out of this process; this
/// class only turns the lines it gets back into a sheet, and a refusal from the source becomes the file's refusal.
/// A PDF is never parsed here, so a PDF built to kill a parser cannot take the API down with it.
/// </summary>
public sealed class PdfImportReader : IImportSheetReader
{
    private readonly IPdfTextSource _source;

    public PdfImportReader(IPdfTextSource source) => _source = source;

    public ImportSource Source => ImportSource.Pdf;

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

        buffer.Position = 0;
        var text = await _source.ReadAsync(buffer, limits, cancellationToken).ConfigureAwait(false);

        if (text.Refusal is { } refusal)
        {
            return ImportSheet.Refused(Source, refusal);
        }

        return PdfTableLines.ToSheet(Source, text.Lines, limits);
    }
}
