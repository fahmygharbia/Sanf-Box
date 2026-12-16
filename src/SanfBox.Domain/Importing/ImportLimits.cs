namespace SanfBox.Domain.Importing;

/// <summary>
/// What an import is allowed to cost before it is refused. A file from a supplier is outside input, so every cap here
/// is a refusal with a sentence rather than a silently truncated import: a file that says it has more rows than this
/// is refused whole, because importing the first part of a price list is worse than importing none of it.
/// </summary>
public sealed record ImportLimits(
    long MaxBytes = 25L * 1024 * 1024,
    int MaxRows = 5000,
    int MaxColumns = 64,
    int MaxCellChars = 2000,
    int MaxPages = 60)
{
    public static ImportLimits Default { get; } = new();
}

/// <summary>
/// What a file is, decided from its name and its first bytes, and refused when it is something we will not open. A
/// macro-enabled file is refused by name before it is opened, and the workbook itself is checked for a macro part too,
/// so renaming a .xlsm to .xlsx does not get it read.
/// </summary>
public static class ImportFileKind
{
    private static readonly string[] MacroExtensions = [".xlsm", ".xlsb", ".xltm", ".docm", ".dotm"];

    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".webp"];

    /// <summary>The kind of file, or null with the reason it was refused.</summary>
    public static bool TryDetect(string? fileName, ReadOnlySpan<byte> head, out ImportSource source, out ImportFault? refusal)
    {
        source = ImportSource.Csv;
        refusal = null;

        var name = (fileName ?? string.Empty).Trim();
        var extension = Path.GetExtension(name).ToLowerInvariant();

        if (name.Length == 0)
        {
            refusal = ImportFault.RefusedFile("مفيش اسم ملف، فمش عارفين نفتحه إزاي.");
            return false;
        }

        if (MacroExtensions.Contains(extension))
        {
            refusal = ImportFault.RefusedFile("الملف ده بيشغّل ماكرو، وإحنا مش بنفتح ملفات فيها ماكرو. صدّره CSV أو XLSX من غير ماكرو.");
            return false;
        }

        if (StartsWith(head, "%PDF-"))
        {
            source = ImportSource.Pdf;
            return true;
        }

        if (IsZip(head))
        {
            switch (extension)
            {
                case ".xlsx":
                    source = ImportSource.Xlsx;
                    return true;
                case ".docx":
                    source = ImportSource.Docx;
                    return true;
                default:
                    refusal = ImportFault.RefusedFile("الملف مضغوط، ومش عارفين نوعه من الاسم. سيب الاسم ينتهي بـ xlsx أو docx.");
                    return false;
            }
        }

        if (ImageExtensions.Contains(extension))
        {
            source = ImportSource.Image;
            return true;
        }

        if (extension is ".csv" or ".txt" or ".tsv")
        {
            source = ImportSource.Csv;
            return true;
        }

        refusal = ImportFault.RefusedFile($"نوع الملف «{extension}» مش من الأنواع اللي بنقراها. المسموح: csv، xlsx، docx، pdf، وصور.");
        return false;
    }

    /// <summary>The byte prefix of a PDF or a ZIP office file, checked without reading the whole file.</summary>
    public static bool StartsWith(ReadOnlySpan<byte> head, string prefix)
    {
        if (head.Length < prefix.Length)
        {
            return false;
        }

        for (var index = 0; index < prefix.Length; index++)
        {
            if (head[index] != (byte)prefix[index])
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsZip(ReadOnlySpan<byte> head) =>
        head.Length >= 4 && head[0] == 0x50 && head[1] == 0x4B && head[2] is 0x03 or 0x05 or 0x07 && head[3] is 0x04 or 0x06 or 0x08;
}
