
/// <summary>
/// The start endpoint's contract, without HTTP: the body the screen sends starts a job and the id it gets
/// back is the one the poll reads. This is the guard that would have caught a start that never registers.
/// </summary>
public sealed class BuildJobsTests
{
    private static SanfBox.Api.BuildJobs Jobs(SanfBox.Api.BuildProgressRegistry registry) =>
        new(
            new StubScopes(),
            registry,
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);

    [Fact]
    public void Starting_a_build_returns_an_id_that_the_poll_can_already_read()
    {
        var registry = new SanfBox.Api.BuildProgressRegistry(TimeProvider.System);
        var jobs = Jobs(registry);

        var id = jobs.Start(new SanfBox.Api.BuildJobs.BuildRequest(
            "marketsyriamall", null, 30, 20000, true, false, null, "account-1"));

        Assert.False(string.IsNullOrWhiteSpace(id));
        var snapshot = registry.Read(id);
        Assert.NotNull(snapshot);
        Assert.Equal("running", snapshot!.Status);
    }

    [Fact]
    public void The_id_the_screen_sent_is_the_id_the_job_registers_under()
    {
        var registry = new SanfBox.Api.BuildProgressRegistry(TimeProvider.System);
        var jobs = Jobs(registry);

        var id = jobs.Start(new SanfBox.Api.BuildJobs.BuildRequest(
            "y4tefg", null, 1, 20000, true, false, "screen-id-123", "account-1"));

        Assert.Equal("screen-id-123", id);
        Assert.NotNull(registry.Read("screen-id-123"));
    }

    /// <summary>A scope factory that throws if the job ever asks for a service: the state machine is what is tested.</summary>
    private sealed class StubScopes : Microsoft.Extensions.DependencyInjection.IServiceScopeFactory
    {
        public Microsoft.Extensions.DependencyInjection.IServiceScope CreateScope() =>
            throw new InvalidOperationException("no services in this test");
    }
}
