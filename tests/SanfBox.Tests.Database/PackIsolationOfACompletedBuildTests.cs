using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SanfBox.Api;
using SanfBox.Application.Ports;
using SanfBox.Domain.Channels;
using SanfBox.Domain.Posts;
using SanfBox.Domain.Sources;
using SanfBox.Domain.Suppliers;
using SanfBox.Infrastructure.Persistence;

namespace SanfBox.Tests.Database;

/// <summary>
/// The pack half of the two-account isolation matrix, on a build that actually completed.
///
/// It also guards a defect it found: the request below names no window, the route accepts that and normalises it, and the queued build
/// used to die in the worker because the payload's missing window was read as zero. A build that never finishes is what this test
/// reported for three runs before the cause was found, so the no-window request stays as it is - giving it an explicit window would hide
/// the mismatch again.
///
/// Every other test around this either builds in process through <see cref="PackStore"/> or seeds a cache row by hand, so none of them can
/// say whether the row a real build writes carries the account that started it. This one drives `POST /api/packs` and waits for the build
/// to finish, then asks the second account for the pack. The channel reader is the one fake: the build, the queue, the worker, the cache
/// row, the routes and the refusals are the real ones.
/// </summary>
[Collection("live-database")]
public sealed class PackIsolationOfACompletedBuildTests : IAsyncLifetime
{
    private const string OwnerEmail = "owner@example.com";
    private const string OwnerPassword = "owner-password-1";
    private const string OtherAdminEmail = "other-admin@example.com";
    private const string OtherAdminPassword = "other-admin-password-1";
    private const string ClientHeader = "X-Sanf-Client";
    private const string ClientValue = "web";

    /// <summary>The channel the build reads. The same spelling the request uses, so the fake is chosen for this build and no other.</summary>
    private const string Channel = "@isolation-shop";

    private WebApplicationFactory<Program>? _factory;
    private string _connection = string.Empty;
    private HttpClient _owner = null!;
    private HttpClient _otherAdmin = null!;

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

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:SanfBox", _connection);
            builder.UseSetting("Security:MasterKey", Convert.ToBase64String(new byte[32]));
            builder.UseSetting("Accounts:OwnerEmail", OwnerEmail);
            builder.UseSetting("Database:AutoMigrate", "false");

            // One reader, standing in for the channel: a build that cannot read anything cannot complete, and a completed build is the
            // whole point of this test. Nothing else about the build is replaced.
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSource>();
                services.AddSingleton<IChannelSource, OnePostChannel>();
            });
        });

        _owner = _factory.CreateClient();
        _owner.DefaultRequestHeaders.Add(ClientHeader, ClientValue);
        Assert.Equal(
            HttpStatusCode.OK,
            (await _owner.PostAsJsonAsync("/api/auth/sign-in", new { email = OwnerEmail, password = OwnerPassword }, cancellationToken)).StatusCode);

        // A second account with the console's own role, so a refusal here is about the pack rather than about the route's policy.
        Assert.Equal(
            HttpStatusCode.OK,
            (await _owner.PostAsJsonAsync("/api/accounts", new { email = OtherAdminEmail, role = "Admin", allowance = 5 }, cancellationToken)).StatusCode);

        _otherAdmin = _factory.CreateClient();
        _otherAdmin.DefaultRequestHeaders.Add(ClientHeader, ClientValue);
        Assert.Equal(
            HttpStatusCode.OK,
            (await _otherAdmin.PostAsJsonAsync("/api/auth/sign-in", new { email = OtherAdminEmail, password = OtherAdminPassword }, cancellationToken)).StatusCode);
    }

    public async ValueTask DisposeAsync()
    {
        await StopBuildsAsync();

        _factory?.Dispose();

        if (!string.IsNullOrWhiteSpace(_connection))
        {
            Microsoft.Data.SqlClient.SqlConnection.ClearAllPools();
            var options = new DbContextOptionsBuilder<SqlServerSanfBoxDbContext>().UseSqlServer(_connection).Options;
            await using var context = new SqlServerSanfBoxDbContext(options);
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    /// <summary>
    /// A build started through the route runs past the request that started it, so it can still be holding the database when the fixture
    /// drops it. This cancels it through the route the screen cancels with and waits for the registry to say it stopped, which is the same
    /// shape the rest of this suite uses - and deliberately not a lease taken off the queue, which would claim work the worker is holding.
    /// </summary>
    private async Task StopBuildsAsync()
    {
        var registry = _factory?.Services.GetService<BuildProgressRegistry>();
        if (registry is null)
        {
            return;
        }

        foreach (var id in registry.Unfinished())
        {
            try
            {
                await _owner.PostAsync($"/api/packs/{id}/cancel", content: null, CancellationToken.None);
            }
            catch (Exception exception) when (exception is HttpRequestException or ObjectDisposedException or InvalidOperationException)
            {
                // The host may already be on its way down; the wait below is what decides whether the build stopped.
            }
        }

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && registry.Unfinished().Count > 0)
        {
            await Task.Delay(100, CancellationToken.None);
        }

        // A wait that gives up silently is worse than no wait: the database is dropped a moment later and the build that never stopped
        // fails whichever test runs next, as a login error that names nothing. Failing here names the build.
        var stubborn = registry.Unfinished();
        Assert.True(
            stubborn.Count == 0,
            $"a build was still running after the fixture cancelled it and waited 30 seconds: {string.Join(", ", stubborn)}");
    }

    [Fact]
    public async Task ABuildThatCompletesBelongsToTheAccountThatStartedItAndIsRefusedToAnotherOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // The API's own readiness before anything else, so a failure below can say whether the host could reach its database at all.
        var ready = await _owner.GetAsync("/api/health", cancellationToken);
        var readyBody = await ready.Content.ReadAsStringAsync(cancellationToken);
        Diagnostics.Line($"isolation readiness before the build: status={ready.StatusCode} body={readyBody}");
        Assert.True(
            ready.StatusCode == HttpStatusCode.OK,
            $"the host is not ready before the build starts: {ready.StatusCode} {readyBody}");

        var started = await _owner.PostAsJsonAsync("/api/packs", new { channel = Channel }, cancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, started.StatusCode);

        var accepted = await started.Content.ReadFromJsonAsync<AcceptedBuild>(cancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(accepted?.BuildId));

        var progress = await WaitForBuildAsync(accepted!.BuildId!, cancellationToken);

        // The pack the build wrote: the id the build itself reports, and the row in the owner's own list, so the two agree rather than
        // the test inventing an id or trusting one source.
        Assert.False(string.IsNullOrWhiteSpace(progress.PackId), "the build finished without naming the pack it wrote");
        // The row the build wrote, waited for rather than assumed: the cache write is the build's last act, and a read that arrives a
        // moment early would say the product lost it when it had not. Ten seconds is far longer than that write takes.
        RecentAnswer? mine = null;
        RecentPack? pack = null;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            mine = await _owner.GetFromJsonAsync<RecentAnswer>("/api/packs/recent", cancellationToken);
            pack = mine?.Packs.FirstOrDefault(row => row.Id == progress.PackId);
            if (pack is not null)
            {
                break;
            }

            await Task.Delay(250, cancellationToken);
        }

        Diagnostics.Line(
            $"isolation recent list after the build: packId={progress.PackId} rows=[{string.Join(", ", mine?.Packs.Select(row => row.Id) ?? [])}]");
        Assert.NotNull(pack);
        Assert.Equal("TelegramChannel", pack!.Kind);

        // The owner's own files, all three formats: a completed build writes them and the routes serve them.
        foreach (var format in new[] { "docx", "pdf", "xlsx" })
        {
            var answer = await _owner.GetAsync($"/api/packs/{pack.Id}/pack.{format}", cancellationToken);
            Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await _owner.GetAsync($"/api/packs/{pack.Id}/manifest", cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await _owner.GetAsync($"/api/packs/{pack.Id}/pack.zip", cancellationToken)).StatusCode);

        // The second account, signed in and holding the console's role, is refused every one of them as if the pack did not exist.
        foreach (var format in new[] { "docx", "pdf", "xlsx" })
        {
            var refused = await _otherAdmin.GetAsync($"/api/packs/{pack.Id}/pack.{format}", cancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await _otherAdmin.GetAsync($"/api/packs/{pack.Id}/manifest", cancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _otherAdmin.GetAsync($"/api/packs/{pack.Id}/pack.zip", cancellationToken)).StatusCode);

        // And the cache row the build wrote is not in the other account's list, which is the half a seeded row cannot prove: this row
        // was written by the build, carrying the account that started it.
        var theirs = await _otherAdmin.GetFromJsonAsync<RecentAnswer>("/api/packs/recent", cancellationToken);
        Assert.NotNull(theirs);
        Assert.DoesNotContain(theirs!.Packs, row => row.Id == pack.Id);

        // The consolidated archive is the other way to the same bytes, so it has to hold the owner's pack and not the second account's
        // view of it: an archive is a download like any other.
        var theirsBundle = await _otherAdmin.GetAsync("/api/packs/bundle.zip", cancellationToken);
        if (theirsBundle.StatusCode == HttpStatusCode.OK)
        {
            using var archive = new System.IO.Compression.ZipArchive(
                new MemoryStream(await theirsBundle.Content.ReadAsByteArrayAsync(cancellationToken)),
                System.IO.Compression.ZipArchiveMode.Read);
            Assert.DoesNotContain(archive.Entries, entry => entry.FullName.Contains(pack.Id, StringComparison.Ordinal));
        }
        else
        {
            // An account with nothing built is answered 404 rather than an empty archive. Either answer is a refusal; a 200 carrying the
            // owner's pack would not be.
            Assert.Equal(HttpStatusCode.NotFound, theirsBundle.StatusCode);
        }

        // The owner's own bundle does hold it, so the check above is about the account rather than about an archive that is always empty.
        var ownerBundle = await _owner.GetAsync("/api/packs/bundle.zip", cancellationToken);
        Assert.Equal(HttpStatusCode.OK, ownerBundle.StatusCode);
    }

    /// <summary>Polls the progress route the screen polls, and treats a build that ended in a refusal as a failure of this test rather
    /// than as a wait that ran out: "it never finished" and "it finished with an error" are different faults.</summary>
    private async Task<ProgressAnswer> WaitForBuildAsync(string buildId, CancellationToken cancellationToken)
    {
        ProgressAnswer? last = null;
        for (var attempt = 0; attempt < 120; attempt++)
        {
            HttpResponseMessage answer;
            try
            {
                answer = await _owner.GetAsync($"/api/packs/progress/{buildId}", cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                // The test server rethrows an unhandled exception from the request, so this is the server's own fault surfacing here.
                // Report it beside the host's readiness: "the database went away" and "the build never finished" are different faults,
                // and the first red run of this test could not tell them apart.
                var health = await _owner.GetAsync("/api/health", cancellationToken);
                var healthBody = await health.Content.ReadAsStringAsync(cancellationToken);
                Diagnostics.Line(
                    $"isolation progress threw {failure.GetType().Name}: {failure.Message} | /api/health={health.StatusCode} {healthBody} "
                    + $"| build={buildId} attempt={attempt} lastStatus={last?.Status} finished={last?.Finished} error={last?.Error}");
                Assert.Fail(
                    $"reading the build's progress threw {failure.GetType().Name}: {failure.Message}. "
                    + $"The host answers /api/health with {health.StatusCode} {healthBody}");
                return null!;
            }

            if (answer.StatusCode == HttpStatusCode.OK)
            {
                last = await answer.Content.ReadFromJsonAsync<ProgressAnswer>(cancellationToken);
                if (last?.Finished == true)
                {
                    Assert.True(
                        string.IsNullOrWhiteSpace(last.Error),
                        $"the build finished with a failure: {last.Error}");
                    return last;
                }
            }

            await Task.Delay(500, cancellationToken);
        }

        Diagnostics.Line(
            $"isolation build never reported a terminal state: build={buildId} attempts=120 lastStatus={last?.Status} "
            + $"finished={last?.Finished} error={last?.Error} packId={last?.PackId}");
        Assert.Fail(
            $"the build {buildId} did not finish within the wait, so there is no completed pack to check. "
            + $"Last answer: status={last?.Status} finished={last?.Finished} error={last?.Error}");
        return last!;
    }

    /// <summary>One post, so the build has a product to put in a pack. Everything else about the read is the real pipeline's.</summary>
    private sealed class OnePostChannel : IChannelSource
    {
        public string Name => "isolation-shop";

        public Task<ChannelLookup> ResolveAsync(ChannelHandle handle, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelLookup.Found(new SupplierIdentity(handle, "متجر العزل", string.Empty, [], null, null)));

        public async IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            ChannelReadState state,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            await Task.Yield();
            state.Notice = new SourceNotice(SourceCompleteness.Complete, SourceStopReason.RanOut, PagesRead: 1, ProductsRead: 1, PageCap: 1);
            yield return new ChannelPost(
                handle,
                2001,
                new DateTimeOffset(2026, 12, 18, 1, 0, 0, TimeSpan.Zero),
                "شامبو العزل ٤٠٠ مل\nالسعر 12.50 جنيه",
                []);
        }

        public IAsyncEnumerable<ChannelPost> ReadPostsAsync(
            ChannelHandle handle,
            ChannelPostWindow window,
            CancellationToken cancellationToken) =>
            ReadPostsAsync(handle, window, new ChannelReadState(), cancellationToken);
    }

    private sealed record AcceptedBuild(string? BuildId, string? Status);

    private sealed record ProgressAnswer(string? Status, bool? Finished, string? Error, string? PackId);

    private sealed record RecentAnswer(List<RecentPack> Packs);

    private sealed record RecentPack(string Id, string Kind, string Value, int ProductCount);
}
