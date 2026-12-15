using SanfBox.Infrastructure.Images;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A machine that cannot read must say which of the two things is missing: the program, or a language.
/// The screen repeats that answer, so the two failures must not be reported as one.
/// </summary>
public sealed class OcrProbeTests
{
    [Fact]
    public async Task A_missing_program_is_named_as_the_program_and_not_as_a_language()
    {
        var options = new ImageReaderOptions { TesseractPath = "/nonexistent/tesseract-that-is-not-there" };

        var readiness = await new OcrProbe(options).CheckAsync(CancellationToken.None);

        Assert.False(readiness.BinaryFound);
        Assert.Equal("tesseract-not-found", readiness.Detail);
        Assert.False(readiness.Ready);
        Assert.Equal(["eng", "ara"], readiness.MissingLanguages);
    }

    [Fact]
    public async Task A_missing_language_is_named_while_the_program_is_found()
    {
        var folder = Directory.CreateTempSubdirectory("tessdata-");
        try
        {
            // Only English is offered here, so Arabic is the one thing missing.
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "traineddata", "eng.traineddata"),
                Path.Combine(folder.FullName, "eng.traineddata"));

            var options = new ImageReaderOptions { Languages = "eng+ara", TessdataPrefix = folder.FullName };

            var readiness = await new OcrProbe(options).CheckAsync(CancellationToken.None);

            Assert.True(readiness.BinaryFound);
            Assert.Equal("language-missing", readiness.Detail);
            Assert.Contains("ara", readiness.MissingLanguages);
            Assert.DoesNotContain("eng", readiness.MissingLanguages);
            Assert.False(readiness.Ready);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
