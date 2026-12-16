using System.Diagnostics;
using System.Reflection;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SanfBox.Application.Importing;
using SanfBox.Domain.Importing;
using SanfBox.Infrastructure.Importing;

namespace SanfBox.Tests.Documents;

/// <summary>
/// The PDF worker's contract, which is what makes an untrusted PDF safe to accept: the parser runs in a child process
/// with a wall clock and a heap ceiling over it, a worker that crashes or will not answer becomes a refused file with a
/// sentence, and the API process is still there afterwards. The last test is the structural half: the assembly that
/// serves requests does not link the parser at all.
/// </summary>
public sealed class PdfWorkerTests
{
    private static readonly ImportLimits Limits = ImportLimits.Default;

    [Fact]
    public async Task AWorkerThatDiesMidFileIsARefusedFileAndTheProcessIsStillHere()
    {
        var script = Script("kill -9 $$");

        try
        {
            var source = new PdfWorkerTextSource(new PdfWorkerOptions { Command = "/bin/sh", WorkerAssemblyPath = script, Timeout = TimeSpan.FromSeconds(20) });
            var text = await source.ReadAsync(new MemoryStream("%PDF-1.7"u8.ToArray()), Limits, TestContext.Current.CancellationToken);

            Assert.NotNull(text.Refusal);
            Assert.Equal("pdf-worker-failed", text.Refusal!.Code);
            Assert.Empty(text.Lines);
            Assert.Contains("XLSX", text.Refusal.Detail, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(script);
        }

        // The point of the child process: this test is still running in the process that would have died.
        Assert.True(true);
    }

    [Fact]
    public async Task AWorkerThatNeverAnswersIsKilledAtTheWallClockAndRefused()
    {
        var script = Script("sleep 30");

        try
        {
            var source = new PdfWorkerTextSource(new PdfWorkerOptions { Command = "/bin/sh", WorkerAssemblyPath = script, Timeout = TimeSpan.FromSeconds(1) });
            var stopwatch = Stopwatch.StartNew();
            var text = await source.ReadAsync(new MemoryStream("%PDF-1.7"u8.ToArray()), Limits, TestContext.Current.CancellationToken);
            stopwatch.Stop();

            Assert.NotNull(text.Refusal);
            Assert.Equal("pdf-worker-timeout", text.Refusal!.Code);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(20), $"the kill took {stopwatch.Elapsed}");
        }
        finally
        {
            File.Delete(script);
        }
    }

    [Fact]
    public async Task AMissingWorkerRefusesTheFileInsteadOfReadingItInThisProcess()
    {
        var source = new PdfWorkerTextSource(new PdfWorkerOptions { WorkerAssemblyPath = Path.Combine(Path.GetTempPath(), "no-such-worker.dll") });
        var text = await source.ReadAsync(new MemoryStream("%PDF-1.7"u8.ToArray()), Limits, TestContext.Current.CancellationToken);

        Assert.NotNull(text.Refusal);
        Assert.Equal("pdf-worker-missing", text.Refusal!.Code);
        Assert.Empty(text.Lines);
    }

    [Fact]
    public void TheAssemblyThatServesRequestsDoesNotLinkThePdfParser()
    {
        var referenced = typeof(PdfImportReader).Assembly.GetReferencedAssemblies().Select(name => name.Name ?? string.Empty).ToList();

        Assert.DoesNotContain(referenced, name => name.Contains("PdfPig", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(referenced, name => name.Contains("UglyToad", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ARealPdfIsReadByTheRealWorkerThroughItsOwnProcess()
    {
        // Latin here on purpose: this test is about the process boundary and the columns, and a font the test machine
        // may not have would make it a test of fonts. The Arabic header case is covered by the line and sheet tests.
        var pdf = Pdf(["Product Name | Price", "Shampoo | 40", "Conditioner | 55"]);
        var worker = Path.Combine(AppContext.BaseDirectory, "SanfBox.Api.dll");
        Assert.True(File.Exists(worker), $"the worker assembly is not beside the tests: {worker}");

        var source = new PdfWorkerTextSource(new PdfWorkerOptions { WorkerAssemblyPath = worker, Timeout = TimeSpan.FromSeconds(60) });
        var text = await source.ReadAsync(new MemoryStream(pdf), Limits, TestContext.Current.CancellationToken);

        Assert.Null(text.Refusal);
        Assert.False(text.Scanned);
        Assert.Contains(text.Lines, line => line.Contains("Product Name", StringComparison.Ordinal));

        var sheet = await new PdfImportReader(source).ReadAsync(new MemoryStream(pdf), "prices.pdf", Limits, TestContext.Current.CancellationToken);
        Assert.Empty(sheet.Faults);
        Assert.Equal(["Product Name", "Price"], sheet.Headers);
        Assert.Equal(2, sheet.Rows.Count);
    }

    private static byte[] Pdf(IReadOnlyList<string> lines)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(20);
                page.DefaultTextStyle(style => style.FontSize(12));
                page.Content().Column(column =>
                {
                    foreach (var line in lines)
                    {
                        column.Item().Text(line);
                    }
                });
            });
        }).GeneratePdf();
    }

    private static string Script(string body)
    {
        var path = Path.Combine(Path.GetTempPath(), "sanfbox-worker-" + Guid.NewGuid().ToString("N") + ".sh");
        File.WriteAllText(path, "#!/bin/sh\n" + body + "\n");
        return path;
    }
}
