using SanfBox.Infrastructure.Images;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A machine that cannot read must say which of the two things is missing: the program, or a language.
/// The screen repeats that answer, so the two failures must not be reported as one.
/// </summary>
public sealed class OcrProbeTests
{
    [Fact]
    public void Accepts_the_documented_path_command_and_existing_tesseract_path_only()
    {
        Assert.True(TesseractExecutable.TryResolve("tesseract", out var pathCommand));
        Assert.Equal("tesseract", pathCommand);

        var folder = Directory.CreateTempSubdirectory("tesseract-path-");
        try
        {
            var program = Path.Combine(folder.FullName, "tesseract");
            File.WriteAllText(program, "not executed");

            Assert.True(TesseractExecutable.TryResolve(program, out var fullPath));
            Assert.Equal(program, fullPath);
            Assert.False(TesseractExecutable.TryResolve(Path.Combine(folder.FullName, "other"), out _));
            Assert.False(TesseractExecutable.TryResolve("tesseract\\n--list-langs", out _));
            Assert.False(TesseractExecutable.TryResolve("", out _));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_missing_program_is_named_as_the_program_and_not_as_a_language()
    {
        var options = new ImageReaderOptions { TesseractPath = "/nonexistent/tesseract-that-is-not-there" };

        var readiness = await new OcrProbe(options).CheckAsync(TestContext.Current.CancellationToken);

        Assert.False(readiness.BinaryFound);
        Assert.Equal("tesseract-not-found", readiness.Detail);
        Assert.False(readiness.Ready);
        Assert.Equal(["eng", "ara"], readiness.MissingLanguages);
    }

    [Fact]
    public async Task A_missing_language_is_named_while_the_program_is_found()
    {
        // The test brings its own tesseract rather than trusting the machine: a CI runner has no tesseract
        // installed, and a test that needs one fails there for a reason that has nothing to do with the code.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var folder = Directory.CreateTempSubdirectory("tessdata-");
        try
        {
            // Only English is offered here, so Arabic is the one thing missing.
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "traineddata", "eng.traineddata"),
                Path.Combine(folder.FullName, "eng.traineddata"));

            var program = Path.Combine(folder.FullName, "tesseract");
            await File.WriteAllTextAsync(
                program,
                "#!/bin/sh\necho 'List of available languages in " + folder.FullName + " (1):'\necho eng\n",
                TestContext.Current.CancellationToken);
            File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            var options = new ImageReaderOptions
            {
                TesseractPath = program,
                Languages = "eng+ara",
                TessdataPrefix = folder.FullName,
            };

            var readiness = await new OcrProbe(options).CheckAsync(TestContext.Current.CancellationToken);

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
