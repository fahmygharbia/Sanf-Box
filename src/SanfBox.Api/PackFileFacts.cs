using SanfBox.Application.Ports;

namespace SanfBox.Api;

/// <summary>
/// What each pack format is called on the wire: the extension a file arrives with, and the content type a browser needs to open
/// it rather than save it as something else. One place, because the store branched on <c>format == PackFormat.Pdf</c> in four
/// spots - every branch written for two formats - and a third format added to them would have been handed over as a Word file
/// with a workbook's bytes.
/// </summary>
public static class PackFileFacts
{
    public static string Extension(PackFormat format) => format switch
    {
        PackFormat.Docx => "docx",
        PackFormat.Pdf => "pdf",
        PackFormat.Xlsx => "xlsx",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format."),
    };

    public static string ContentType(PackFormat format) => format switch
    {
        PackFormat.Docx => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        PackFormat.Pdf => "application/pdf",
        PackFormat.Xlsx => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Unknown format."),
    };
}
