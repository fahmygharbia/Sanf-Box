namespace SanfBox.Infrastructure.Images;

/// <summary>Accepts only the configured Tesseract command name or an existing full path to that executable.</summary>
internal static class TesseractExecutable
{
    public static bool TryResolve(string? configuredPath, out string executablePath)
    {
        executablePath = string.Empty;
        if (string.IsNullOrWhiteSpace(configuredPath) || configuredPath.Any(char.IsControl))
        {
            return false;
        }

        if (IsOnPathCommand(configuredPath))
        {
            executablePath = configuredPath;
            return true;
        }

        if (!Path.IsPathFullyQualified(configuredPath)
            || !IsTesseractFileName(Path.GetFileName(configuredPath))
            || !File.Exists(configuredPath))
        {
            return false;
        }

        executablePath = configuredPath;
        return true;
    }

    private static bool IsOnPathCommand(string path) =>
        string.Equals(path, "tesseract", StringComparison.Ordinal)
        || (OperatingSystem.IsWindows() && string.Equals(path, "tesseract.exe", StringComparison.OrdinalIgnoreCase));

    private static bool IsTesseractFileName(string fileName) =>
        string.Equals(fileName, "tesseract", OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
        || (OperatingSystem.IsWindows() && string.Equals(fileName, "tesseract.exe", StringComparison.OrdinalIgnoreCase));
}
