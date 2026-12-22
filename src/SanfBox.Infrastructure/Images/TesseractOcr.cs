using System.Diagnostics;
using System.Globalization;

namespace SanfBox.Infrastructure.Images;

/// <summary>Runs tesseract over one picture and returns its words with their boxes.</summary>
public sealed class TesseractOcr
{
    private readonly ImageReaderOptions _options;

    public TesseractOcr(ImageReaderOptions options) => _options = options;

    public async Task<IReadOnlyList<OcrToken>> ReadAsync(string imagePath, CancellationToken cancellationToken)
    {
        if (!TesseractExecutable.TryResolve(_options.TesseractPath, out var executablePath))
        {
            throw new OcrUnavailableException("Tesseract is not installed or not on PATH.");
        }

        var start = new ProcessStartInfo
        {
            FileName = executablePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        start.ArgumentList.Add(imagePath);
        start.ArgumentList.Add("stdout");
        start.ArgumentList.Add("-l");
        start.ArgumentList.Add(_options.Languages);
        start.ArgumentList.Add("--psm");
        start.ArgumentList.Add(_options.PageSegmentationMode);
        start.ArgumentList.Add("tsv");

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
            throw new OcrUnavailableException("Tesseract is not installed or not on PATH.", error);
        }

        var output = await process.StandardOutput.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            throw new OcrUnavailableException("Tesseract exited with " + process.ExitCode.ToString(CultureInfo.InvariantCulture) + ".");
        }

        return Parse(output);
    }

    private static IReadOnlyList<OcrToken> Parse(string tsv)
    {
        var tokens = new List<OcrToken>();
        var lines = tsv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length == 0)
        {
            return tokens;
        }

        // The tsv output is a config file tesseract has to find in its tessdata folder. When it cannot, it prints plain
        // text and exits cleanly, which used to come back as "no words found" - a silent nothing that looks like an
        // empty picture. A first line that is not the tsv header is that failure, said out loud.
        if (!lines[0].StartsWith("level\t", StringComparison.Ordinal))
        {
            throw new OcrUnavailableException("tesseract did not answer in tsv; its tessdata folder is probably missing the tsv config.");
        }

        var header = lines[0].Split('\t');
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < header.Length; i++)
        {
            index[header[i]] = i;
        }

        if (!index.TryGetValue("level", out var levelAt))
        {
            return tokens;
        }

        foreach (var line in lines.Skip(1))
        {
            var parts = line.Split('\t');
            if (parts.Length < header.Length || parts[levelAt] != "5")
            {
                continue;
            }

            var text = parts[index["text"]].Trim();
            if (text.Length == 0)
            {
                continue;
            }

            tokens.Add(new OcrToken(
                text,
                double.Parse(parts[index["conf"]], CultureInfo.InvariantCulture),
                int.Parse(parts[index["left"]], CultureInfo.InvariantCulture),
                int.Parse(parts[index["top"]], CultureInfo.InvariantCulture),
                int.Parse(parts[index["width"]], CultureInfo.InvariantCulture),
                int.Parse(parts[index["height"]], CultureInfo.InvariantCulture),
                int.Parse(parts[index["line_num"]], CultureInfo.InvariantCulture)));
        }

        return tokens;
    }
}
