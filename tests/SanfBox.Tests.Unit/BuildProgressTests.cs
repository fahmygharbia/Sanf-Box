using SanfBox.Api;
using SanfBox.Application.Building;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The screen polls the id it sent, so the build has to register under exactly that id and keep a log the
/// screen can read while it runs and after it stops.
/// </summary>
public sealed class BuildProgressTests
{
    private static BuildProgressRegistry Registry() => new(TimeProvider.System);

    [Fact]
    public void An_unknown_id_reads_as_nothing_rather_than_an_empty_build()
    {
        Assert.Null(Registry().Read("never-started"));
    }

    [Fact]
    public void The_build_registers_under_the_id_the_screen_sent_and_reports_its_stage()
    {
        var registry = Registry();
        const string id = "6f1c9a44-screen-id";

        registry.Start(id);
        registry.Report(id, new PackProgress(PackStage.ReadingPosts, 50, 0, "Reading posts"));

        var snapshot = registry.Read(id);

        Assert.NotNull(snapshot);
        Assert.Equal(nameof(PackStage.ReadingPosts), snapshot!.Stage);
        Assert.Equal("بنقرا البوستات", snapshot.StageLabel);
        Assert.Equal(50, snapshot.PostsRead);
        Assert.False(snapshot.Finished);
        Assert.Contains(snapshot.Log, line => line.Text.Contains("50", StringComparison.Ordinal));
    }

    [Fact]
    public void A_finished_build_keeps_its_log_and_its_reason()
    {
        var registry = Registry();
        const string id = "build-two";

        registry.Start(id);
        registry.Report(id, new PackProgress(PackStage.Assembling, 37, 37, "Assembling"));
        registry.Warn(id, "3 صور مانزلتش");
        registry.Finish(id, null);

        var snapshot = registry.Read(id);

        Assert.NotNull(snapshot);
        Assert.True(snapshot!.Finished);
        Assert.Null(snapshot.Error);
        Assert.Contains(snapshot.Log, line => line.Kind == "warn");
        Assert.Equal("done", snapshot.Log[^1].Kind);
        Assert.Equal(37, snapshot.ProductsFound);
    }

    [Fact]
    public void A_failure_puts_the_reason_in_the_log_as_the_last_line()
    {
        var registry = Registry();
        const string id = "build-three";

        registry.Start(id);
        registry.Finish(id, "البناء وقف في مرحلة «كتابة الملفات»");

        var snapshot = registry.Read(id);

        Assert.NotNull(snapshot);
        Assert.Equal("error", snapshot!.Log[^1].Kind);
        Assert.Contains("كتابة الملفات", snapshot.Log[^1].Text, StringComparison.Ordinal);
    }
}
