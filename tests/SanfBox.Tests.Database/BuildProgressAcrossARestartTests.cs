using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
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

    private sealed record AcceptedBuild(string BuildId, string Status);

    private sealed record ProgressView(string Status, bool Finished, string? Error, int ProductsFound, bool FromRecord);
}
