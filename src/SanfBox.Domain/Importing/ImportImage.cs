namespace SanfBox.Domain.Importing;

/// <summary>
/// A picture offered as a product photo. The bytes decide what it is, not the name it arrived under: a file called
/// photo.jpg that is not a picture is refused, and the four kinds we accept are recognised by their own signatures.
/// </summary>
public static class ImportImage
{
    /// <summary>Big enough for a phone photo, small enough that a batch of them is not a memory problem.</summary>
    public const long MaxBytes = 8L * 1024 * 1024;

    public static bool TryDetect(ReadOnlySpan<byte> bytes, out string extension)
    {
        extension = string.Empty;

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
        {
            extension = ".jpg";
            return true;
        }

        if (bytes.Length >= 8
            && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
            && bytes[4] == 0x0D && bytes[5] == 0x0A && bytes[6] == 0x1A && bytes[7] == 0x0A)
        {
            extension = ".png";
            return true;
        }

        if (bytes.Length >= 12
            && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
            && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P')
        {
            extension = ".webp";
            return true;
        }

        return false;
    }

    /// <summary>The refusal for bytes that are not a picture we accept, or null when they are.</summary>
    public static ImportFault? Refuse(ReadOnlySpan<byte> bytes, string? fileName)
    {
        if (bytes.Length == 0)
        {
            return ImportFault.RefusedFile("الملف فاضي.");
        }

        if (bytes.Length > MaxBytes)
        {
            return ImportFault.RefusedFile($"الصورة أكبر من {MaxBytes / (1024 * 1024)} ميجابايت.");
        }

        if (!TryDetect(bytes, out _))
        {
            var name = string.IsNullOrWhiteSpace(fileName) ? "الملف" : $"«{fileName}»";
            return ImportFault.RefusedFile($"{name} مش صورة بنعرفها. المسموح: JPG أو PNG أو WebP.");
        }

        return null;
    }

    /// <summary>A name for a product taken from the picture's file name, marked as inferred wherever it is stored.</summary>
    public static string TitleFromFileName(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName ?? string.Empty).Trim();
        var cleaned = new string(name.Select(character => character is '_' or '-' ? ' ' : character).ToArray());
        cleaned = string.Join(' ', cleaned.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        return cleaned.Length == 0 ? "منتج من صورة" : cleaned;
    }
}
