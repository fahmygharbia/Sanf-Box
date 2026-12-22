using System.Diagnostics;

namespace SanfBox.Infrastructure.Images;

/// <summary>What the local reader can actually do on this machine, said plainly instead of failing per post.</summary>
public sealed record OcrReadiness(bool BinaryFound, IReadOnlyList<string> Languages, IReadOnlyList<string> MissingLanguages, string? Detail)
{
    /// <summary>Ready means the program is there and every language the settings ask for is there.</summary>
    public bool Ready => BinaryFound && MissingLanguages.Count == 0;
}

/// <summary>
/// Asks tesseract what it has before a build relies on it. A missing program and a missing language are
/// different failures and the screen names which one it is, because the fix is different for each.
/// </summary>
public sealed class OcrProbe
{
    private readonly ImageReaderOptions _options;

    public OcrProbe(ImageReaderOptions options) => _options = options;

    public async Task<OcrReadiness> CheckAsync(CancellationToken cancellationToken)
    {
        if (!TesseractExecutable.TryResolve(_options.TesseractPath, out var executablePath))
        {
            return new OcrReadiness(false, [], Wanted(_options.Languages), "tesseract-not-found");
        }

        var start = new ProcessStartInfo
        {
            FileName = executablePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        start.ArgumentList.Add("--list-langs");
        if (!string.IsNullOrWhiteSpace(_options.TessdataPrefix))
        {
            start.Environment["TESSDATA_PREFIX"] = _options.TessdataPrefix;
        }

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return new OcrReadiness(false, [], Wanted(_options.Languages), "tesseract-not-found");
        }

        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        var languages = output
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.Contains(' ', StringComparison.Ordinal))
            .ToList();

        if (process.ExitCode != 0)
        {
            return new OcrReadiness(true, languages, Wanted(_options.Languages), "tesseract-refused");
        }

        var missing = Wanted(_options.Languages)
            .Where(language => !languages.Contains(language, StringComparer.Ordinal))
            .ToList();

        return new OcrReadiness(true, languages, missing, missing.Count == 0 ? null : "language-missing");
    }

    private static List<string> Wanted(string languages) =>
        [.. languages.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}
