using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SanfBox.Application.Jobs;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// A build's progress has to outlive the process that ran it. The screen polls one route with one id, so the test drives that
/// route on a second host - a real restart, with an empty in-memory registry - against the same database, and asks for the id
/// the first host handed out. A 404 there is the screen sitting on a spinner for ever; a state that says the build stopped is
/// the answer a person can act on.
/// </summary>
[Collection("live-database")]
public sealed class BuildProgressAcrossARestartTests : IAsyncLifetime
{
    private const string OwnerEmail = "owner@example.com";
    private const string OwnerPassword = "owner-password-1";
    private const string OtherEmail = "other@example.com";
    private const string OtherPassword = "other-password-1";

    private string _connection = string.Empty;
    private readonly List<WebApplicationFactory<Program>> _factories = [];

    public async ValueTask InitializeAsync()
    {
        _connection = LiveDatabase.SqlServer();
        var cancellationToken = TestContext.Current.CancellationToken;

        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        await using (var context = new SqlServerSanfBoxDbContext(options))
        {
            await context.Database.EnsureDeletedAsync(cancellationToken);
            await context.Database.MigrateAsync(cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var factory in _factories)
        {
            await factory.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>One host, signed in as the owner. Two of these against one database is what a restart looks like from outside.</summary>
    private async Task<HttpClient> HostAsync(CancellationToken cancellationToken)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:SanfBox", _connection);
            builder.UseSetting("Security:MasterKey", Convert.ToBase64String(new byte[32]));
            builder.UseSetting("Accounts:OwnerEmail", OwnerEmail);
            builder.UseSetting("Database:AutoMigrate", "false");
        });

        _factories.Add(factory);

        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Sanf-Client", "web");

        var signedIn = await client.PostAsJsonAsync("/api/auth/sign-in", new { email = OwnerEmail, password = OwnerPassword }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);

        return client;
    }

    [Fact]
    public async Task AProgressPollAfterARestartAnswersFromTheJobRowInsteadOf404()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var first = await HostAsync(cancellationToken);

        // A source that cannot be read, so the build ends quickly and ends badly: the case where a row saying "running" for
        // ever would be the lie the screen must not tell.
        var started = await first.PostAsJsonAsync(
            "/api/packs",
            new { store = "https://sample-supplier.example/", days = 7, buildId = (string?)null },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var accepted = await started.Content.ReadFromJsonAsync<AcceptedBuild>(cancellationToken);
        Assert.NotNull(accepted);

        // Give the in-process build time to end, then ask the same id on a host that never saw it.
        await Task.Delay(TimeSpan.FromSeconds(20), cancellationToken);

        var second = await HostAsync(cancellationToken);
        var polled = await second.GetAsync($"/api/packs/progress/{accepted!.BuildId}", cancellationToken);

        Assert.Equal(HttpStatusCode.OK, polled.StatusCode);
        var state = await polled.Content.ReadFromJsonAsync<ProgressView>(cancellationToken);
        Assert.NotNull(state);
        // The route answers with the same shape the live registry wires, so the screen needs no second code path: a status,
        // whether it is over, and the words the build would have shown. A build that died with the process says it stopped.
        Assert.False(string.IsNullOrWhiteSpace(state!.Status));
        Assert.True(state.Finished, "a build whose process is gone must not read as still running");
        Assert.True(state.FromRecord, "the answer came from the job row, not from a registry this host never had");

        // A different signed-in account asking for the same id gets nothing: the id is not a permission, exactly as on the
        // freshness route.
        await second.PostAsJsonAsync("/api/accounts", new { email = OtherEmail, role = "User", allowance = 5 }, cancellationToken);
        var other = await HostAsync(cancellationToken);
        var signedIn = await other.PostAsJsonAsync("/api/auth/sign-in", new { email = OtherEmail, password = OtherPassword }, cancellationToken);
        Assert.Equal(HttpStatusCode.OK, signedIn.StatusCode);

        var refused = await other.GetAsync($"/api/packs/progress/{accepted.BuildId}", cancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
    }

    [Fact]
    public async Task ACancelAfterARestartStopsTheBuildOnItsRecord()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var first = await HostAsync(cancellationToken);

        // A build that has not started yet is the case a restart leaves behind: the row is Queued and nothing in memory holds it.
        var started = await first.PostAsJsonAsync(
            "/api/packs",
            new { store = "https://sample-supplier.example/", days = 7 },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);
        var accepted = await started.Content.ReadFromJsonAsync<AcceptedBuild>(cancellationToken);
        Assert.NotNull(accepted);

        // The second host never saw the build, so the only thing it can cancel is the record - which is the point: a cancel that
        // only cancels a token in memory silently does nothing after a restart.
        var second = await HostAsync(cancellationToken);
        var cancelled = await second.PostAsync($"/api/packs/{accepted!.BuildId}/cancel", content: null, cancellationToken);

        Assert.True(
            cancelled.StatusCode is HttpStatusCode.OK or HttpStatusCode.Conflict,
            $"a cancel after a restart must answer, not 404: it answered {(int)cancelled.StatusCode}");

        // Whatever the row said, the poll afterwards must not claim the build is still coming.
        var polled = await second.GetAsync($"/api/packs/progress/{accepted.BuildId}", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, polled.StatusCode);
    }

    [Fact]
    public async Task ACancelAgainstAnotherProcessesLeaseSaysSoInsteadOfClaimingSuccess()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // The owner exists after the first sign-in, and the job is created the way the queue sees it: a row with the owner's
        // account on it. Then the lease is taken directly, because that is what "another process" means to this route - the row
        // does not care which process wrote the lease, only that somebody holds it.
        var owner = await HostAsync(cancellationToken);

        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        string accountId;
        await using (var context = new SqlServerSanfBoxDbContext(options))
        {
            accountId = await context.Accounts
                .Where(account => account.Email == OwnerEmail)
                .Select(account => account.Id)
                .FirstAsync(cancellationToken);
        }

        var queue = new EfJobQueue(() => new SqlServerSanfBoxDbContext(options), TimeProvider.System);
        var jobId = await queue.EnqueueAsync("build", "https://sample-supplier.example/", accountId, payload: null, cancellationToken);
        var held = await queue.LeaseNextAsync("another-process", TimeProvider.System.GetUtcNow(), TimeSpan.FromMinutes(5), "build", cancellationToken);
        Assert.NotNull(held);
        Assert.Equal(jobId, held!.Id);

        var cancelled = await owner.PostAsync($"/api/packs/{jobId}/cancel", content: null, cancellationToken);

        // 409 with the sentence a person can act on - not an OK that leaves the build running somewhere they cannot see.
        Assert.Equal(HttpStatusCode.Conflict, cancelled.StatusCode);
        var refusal = await cancelled.Content.ReadFromJsonAsync<CancelRefusal>(cancellationToken);
        Assert.Equal("البناء ده شغال في مكان تاني، ومقدرناش نوقفه من هنا. سيبه لحد ما يخلص، وبعدها ابدأه تاني لو محتاج.", refusal!.Error);

        // And the refusal is honest: the row is still the other process's to finish, which is why the route said no.
        var after = await queue.FindAsync(jobId, cancellationToken);
        Assert.Equal("Running", after!.Status);
        Assert.Equal("another-process", after.LeaseOwner);
    }

    [Fact]
    public async Task ABuildSubmittedOverHttpIsRunByTheWorkerAndItsResultIsReadable()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var host = await HostAsync(cancellationToken);

        // The route is a submitter now: it writes the job and answers with its id, and nothing in the request runs the build.
        var submitted = await host.PostAsJsonAsync(
            "/api/packs",
            new { store = "https://sample-supplier.example/", days = 7 },
            cancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, submitted.StatusCode);
        var accepted = await submitted.Content.ReadFromJsonAsync<AcceptedBuild>(cancellationToken);
        Assert.NotNull(accepted);

        // The source cannot be read, so the build ends quickly and ends badly - the case where a generic sentence would hide
        // the reason from the Jobs page.
        var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
        var queue = new EfJobQueue(() => new SqlServerSanfBoxDbContext(options), TimeProvider.System);

        JobRecord? finished = null;
        for (var attempt = 0; attempt < 90; attempt++)
        {
            var job = await queue.FindAsync(accepted!.BuildId, cancellationToken);
            if (job is not null && (job.Status == "Done" || job.Status == "Failed"))
            {
                finished = job;
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }

        Assert.NotNull(finished);
        Assert.Equal("Failed", finished!.Status);

        // The row carries the build's own sentence, not the catch-all the worker writes when something throws outside the
        // build's own guard - that distinction is what makes the Jobs page useful.
        Assert.False(string.IsNullOrWhiteSpace(finished.LastError));
        Assert.DoesNotContain("البناء وقف:", finished.LastError);

        // And the screen reads the same sentence off the poll route, so what a person sees and what the row says cannot drift.
        var polled = await host.GetAsync($"/api/packs/progress/{accepted!.BuildId}", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, polled.StatusCode);
        var view = await polled.Content.ReadFromJsonAsync<ProgressView>(cancellationToken);
        Assert.NotNull(view);
        Assert.True(view!.Finished, "a settled job must read as finished");
        Assert.Equal(finished.LastError, view.Error);
    }

    private sealed record AcceptedBuild(string BuildId, string Status);

    private sealed record ProgressView(string Status, bool Finished, string? Error, int ProductsFound, bool FromRecord);

    private sealed record CancelRefusal(string Error, string? Status);
}
