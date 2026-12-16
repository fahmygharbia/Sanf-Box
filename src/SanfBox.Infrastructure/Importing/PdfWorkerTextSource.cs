using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;

namespace SanfBox.Infrastructure.Importing;

/// <summary>How the PDF worker is run, and how far it is allowed to go before it is killed.</summary>
public sealed class PdfWorkerOptions
{
    public const string SectionName = "Importing:PdfWorker";

    /// <summary>The executable that starts the worker. The dotnet host by default.</summary>
    public string Command { get; set; } = "dotnet";

    /// <summary>The worker assembly. Found beside the running program when this is empty.</summary>
    public string? WorkerAssemblyPath { get; set; }

    /// <summary>Wall clock. A worker still running when this passes is killed and the file is refused.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>The managed heap ceiling for the child, in bytes. 512 MiB by default.</summary>
    public long HeapLimitBytes { get; set; } = 512L * 1024 * 1024;
}

/// <summary>
/// Reads a PDF in a child process, and treats everything that child does as untrusted. The child gets a hard wall-clock
/// kill and a managed-heap ceiling; a trip, a crash or a missing worker is a refused file with a sentence, never a
/// request that hangs or an API that dies. The parser is only ever linked into the child, which is the same binary
/// re-invoked with one argument, so there is no second thing to deploy.
/// </summary>
public sealed class PdfWorkerTextSource : IPdfTextSource
{
    private readonly PdfWorkerOptions _options;

    public PdfWorkerTextSource(PdfWorkerOptions options) => _options = options;

    public async Task<PdfText> ReadAsync(Stream content, ImportLimits limits, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(limits);

        var assembly = WorkerAssembly();
        if (assembly is null)
        {
            return PdfText.Refused("pdf-worker-missing", "مفيش قارئ PDF على الجهاز ده، فمش قادرين نقرا الملف. ابعته XLSX أو CSV.");
        }

        var folder = Path.Combine(Path.GetTempPath(), "sanfbox-pdf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var input = Path.Combine(folder, "input.pdf");

        try
        {
            await using (var file = File.Create(input))
            {
                await content.CopyToAsync(file, cancellationToken).ConfigureAwait(false);
            }

            return await RunAsync(assembly, input, limits, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temp folder is not worth failing an import over.
            }
        }
    }

    private async Task<PdfText> RunAsync(string assembly, string input, ImportLimits limits, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo
        {
            FileName = _options.Command,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        start.ArgumentList.Add(assembly);
        start.ArgumentList.Add("--pdf-worker");
        start.ArgumentList.Add(input);
        start.ArgumentList.Add(limits.MaxPages.ToString(CultureInfo.InvariantCulture));

        // A ceiling on the child's managed heap: a PDF built to allocate its way through the machine hits this before
        // it hits the machine. Native allocations are bounded by the wall clock below instead.
        start.Environment["DOTNET_GCHeapHardLimit"] = "0x" + _options.HeapLimitBytes.ToString("X", CultureInfo.InvariantCulture);

        using var process = new Process { StartInfo = start };
        try
        {
            process.Start();
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return PdfText.Refused("pdf-worker-missing", "مش قادرين نشغّل قارئ الـ PDF. ابعته XLSX أو CSV.");
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);

        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            return PdfText.Refused("pdf-worker-timeout", "الملف واخد وقت أطول من المسموح في القراءة، فاتقفل. حوّله XLSX أو ابعته أصغر.");
        }

        if (process.ExitCode != 0)
        {
            // A worker killed by its heap ceiling exits non-zero with the runtime's own message on stderr.
            return PdfText.Refused("pdf-worker-failed", "قارئ الـ PDF قفل وهو بيقرا الملف. غالبًا الملف تلف أو محمي. حوّله XLSX.");
        }

        var text = await output.ConfigureAwait(false);
        _ = await error.ConfigureAwait(false);
        return Parse(text);
    }

    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            // Already gone.
        }
    }

    /// <summary>The worker's answer: its lines, or the refusal it decided on.</summary>
    public static PdfText Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.TryGetProperty("refusal", out var refusal) && refusal.ValueKind == JsonValueKind.Object)
            {
                var code = refusal.TryGetProperty("code", out var codeValue) ? codeValue.GetString() ?? "refused-file" : "refused-file";
                var detail = refusal.TryGetProperty("detail", out var detailValue) ? detailValue.GetString() ?? "الملف مش مقروء." : "الملف مش مقروء.";
                return PdfText.Refused(code, detail);
            }

            var scanned = root.TryGetProperty("scanned", out var scannedValue) && scannedValue.ValueKind == JsonValueKind.True;
            var lines = root.TryGetProperty("lines", out var linesValue) && linesValue.ValueKind == JsonValueKind.Array
                ? linesValue.EnumerateArray().Select(line => line.GetString() ?? string.Empty).ToList()
                : [];

            return PdfText.Of(lines, scanned);
        }
        catch (JsonException)
        {
            return PdfText.Refused("pdf-worker-failed", "قارئ الـ PDF رجّع رد مش مفهوم. حوّل الملف XLSX.");
        }
    }

    /// <summary>The worker assembly, looked for beside the running program when the option does not name one.</summary>
    private string? WorkerAssembly()
    {
        if (!string.IsNullOrWhiteSpace(_options.WorkerAssemblyPath))
        {
            return File.Exists(_options.WorkerAssemblyPath) ? _options.WorkerAssemblyPath : null;
        }

        foreach (var candidate in new[] { "SanfBox.Api.dll", "SanfBox.Api.exe" })
        {
            var path = Path.Combine(AppContext.BaseDirectory, candidate);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }
}
