using System.Text.Json;
using SanfBox.Application.Ports;
using SanfBox.Cli;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The held-out runner: a folder of posts and the products a person says they hold, scored by the same arithmetic the
/// suite's benchmark uses. The sets here are tiny and invented, because what is being proved is the harness - a real set
/// of authorised groups is a folder somebody points the script at, not a file in this repository.
/// </summary>
public sealed class HeldOutCommandTests
{
    [Fact]
    public async Task TheRunnerScoresASetAndPrintsWhatItRead()
    {
        var directory = Set(
            """
            [
              { "id": 1, "text": "شامبو بزيت الارجان\nسعر الجمله 40 ج" },
              { "id": 2, "text": "أهلاً بيكم في قناتنا" },
              { "id": 3, "text": "بلسم بالبروتين\nسعر الجمله 45 ج" }
            ]
            """,
            """["شامبو بزيت الارجان", "بلسم بالبروتين"]""");

        try
        {
            var output = new StringWriter();
            var exit = await HeldOutCommand.RunAsync(directory, new NoReader(), output, TestContext.Current.CancellationToken);
            var text = output.ToString();

            Assert.Equal(0, exit);
            Assert.Contains("produced: 2", text, StringComparison.Ordinal);
            Assert.Contains("matched: 2", text, StringComparison.Ordinal);
            Assert.Contains("expected: 2", text, StringComparison.Ordinal);
            Assert.Contains("precision: 100.0", text, StringComparison.Ordinal);
            Assert.Contains("recall: 100.0", text, StringComparison.Ordinal);
            Assert.DoesNotContain("missed:", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task AProductTheSetSaysExistsAndTheReadMissedIsNamedAsMissed()
    {
        var directory = Set(
            """
            [
              { "id": 1, "text": "شامبو بزيت الارجان\nسعر الجمله 40 ج" }
            ]
            """,
            """["شامبو بزيت الارجان", "كريم مرطب"]""");

        try
        {
            var output = new StringWriter();
            var exit = await HeldOutCommand.RunAsync(directory, new NoReader(), output, TestContext.Current.CancellationToken);
            var text = output.ToString();

            Assert.Equal(0, exit);
            Assert.Contains("expected: 2", text, StringComparison.Ordinal);
            Assert.Contains("recall: 50.0", text, StringComparison.Ordinal);
            Assert.Contains("missed: كريم مرطب", text, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task AFolderWithoutItsManifestIsRefusedWithTheReason()
    {
        var directory = Path.Combine(Path.GetTempPath(), "sanfbox-heldout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "posts.json"), "[]", TestContext.Current.CancellationToken);

        try
        {
            var output = new StringWriter();
            var exit = await HeldOutCommand.RunAsync(directory, new NoReader(), output, TestContext.Current.CancellationToken);

            Assert.Equal(2, exit);
            Assert.Contains("no expected.json in", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    private static string Set(string posts, string expected)
    {
        var directory = Path.Combine(Path.GetTempPath(), "sanfbox-heldout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "posts.json"), posts);
        File.WriteAllText(Path.Combine(directory, "expected.json"), expected);

        // The manifest is parsed here too, so a malformed set fails in the test rather than in the runner.
        JsonDocument.Parse(posts).Dispose();
        JsonDocument.Parse(expected).Dispose();
        return directory;
    }

    /// <summary>A set of text posts reads no pictures, so the reader is never asked for one.</summary>
    private sealed class NoReader : IProductImageReader
    {
        public Task<ProductImageReading> ReadAsync(byte[] image, string? postText, int? textUnitsPerCarton, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("a text-only set asked for a picture read");
    }
}
