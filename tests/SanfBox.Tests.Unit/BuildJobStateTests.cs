using SanfBox.Api;
using SanfBox.Application.Building;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The build is a job behind an id now, so the state machine is what the screen depends on: it must be
/// pollable from the first instant, hand over the finished pack, and stop when it is told to.
/// </summary>
public sealed class BuildJobStateTests
{
    private static BuildProgressRegistry Registry() => new(TimeProvider.System);

    [Fact]
    public void A_build_is_pollable_before_any_work_has_run()
    {
        var registry = Registry();
        registry.Start("b1");

        var snapshot = registry.Read("b1");

        Assert.NotNull(snapshot);
        Assert.Equal("running", snapshot!.Status);
        Assert.False(snapshot.Finished);
        Assert.Null(snapshot.SummaryJson);
    }

    [Fact]
    public void The_finished_pack_is_handed_over_through_the_poll()
    {
        var registry = Registry();
        registry.Start("b2");
        registry.Complete("b2", "{\"id\":\"pack-1\"}", "pack-1");

        var snapshot = registry.Read("b2");

        Assert.NotNull(snapshot);
        Assert.True(snapshot!.Finished);
        Assert.Equal("done", snapshot.Status);
        Assert.Equal("pack-1", snapshot.PackId);
        Assert.Contains("pack-1", snapshot.SummaryJson!, StringComparison.Ordinal);
        Assert.Equal("done", snapshot.Log[^1].Kind);
    }

    [Fact]
    public void Cancelling_stops_the_work_the_job_is_watching()
    {
        var registry = Registry();
        registry.Start("b3");
        var token = registry.Token("b3");

        Assert.True(registry.Cancel("b3"));
        Assert.True(token.IsCancellationRequested);
        Assert.Equal("cancelled", registry.Read("b3")!.Status);
    }

    [Fact]
    public void A_finished_build_cannot_be_cancelled_and_an_unknown_id_reads_as_nothing()
    {
        var registry = Registry();
        registry.Start("b4");
        registry.Finish("b4", "البناء وقف");

        Assert.False(registry.Cancel("b4"));
        Assert.Null(registry.Read("nothing-here"));
        Assert.Equal("failed", registry.Read("b4")!.Status);
    }
}
