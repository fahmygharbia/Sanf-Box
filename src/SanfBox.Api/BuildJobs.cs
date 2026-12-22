using System.Text.Json.Nodes;
using SanfBox.Application.Accounts;
using SanfBox.Application.Building;

namespace SanfBox.Api;

/// <summary>
/// Runs a build outside the request that asked for it. The request answers at once with the build's id, so
/// no client timeout can kill a build and no proxy can cut it off at forty seconds: the screen watches the
/// id instead of holding a connection open for minutes.
/// </summary>
public sealed class BuildJobs
{
    private readonly IServiceScopeFactory _scopes;
    private readonly BuildProgressRegistry _registry;
    private readonly ILoggerFactory _loggers;

    /// <summary>
    /// The queue, when there is one: the build's outcome is written to its job row so a process that dies before reporting
    /// leaves a record, and a build that failed leaves the sentence it failed with where the Jobs screen reads it.
    /// </summary>
    private readonly SanfBox.Application.Jobs.IJobQueue? _queue;

    /// <summary>The name this process claims work under. A restart is a new name, which is how a stale lease is spotted.</summary>
    private readonly string _worker = "api-" + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public BuildJobs(IServiceScopeFactory scopes, BuildProgressRegistry registry, ILoggerFactory loggers)
        : this(scopes, registry, loggers, queue: null)
    {
    }

    public BuildJobs(
        IServiceScopeFactory scopes,
        BuildProgressRegistry registry,
        ILoggerFactory loggers,
        SanfBox.Application.Jobs.IJobQueue? queue)
    {
        _scopes = scopes;
        _registry = registry;
        _loggers = loggers;
        _queue = queue;
    }

    /// <summary>Starts the work and returns the id the screen polls. Nothing here waits for the build.</summary>
    public string Start(BuildRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var id = string.IsNullOrWhiteSpace(request.BuildId)
            ? Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture)
            : request.BuildId;

        _registry.Start(id, request.AccountId);
        var token = _registry.Token(id);

        _ = Task.Run(
            async () =>
            {
                var logger = _loggers.CreateLogger("SanfBox.BuildJobs");
                try
                {
                    using var scope = _scopes.CreateScope();
                    var services = scope.ServiceProvider;
                    var outcome = await PackBuild.RunAsync(
                        request.Channel,
                        request.Store,
                        request.Days,
                        request.MaxPosts,
                        request.ReadPictures,
                        request.Force,
                        id,
                        services.GetRequiredService<BuildSanfBoxHandler>(),
                        services.GetRequiredService<BuildStorePackHandler>(),
                        services.GetRequiredService<PackStore>(),
                        services,
                        request.AccountId,
                        services.GetService<IAccountStore>(),
                        token).ConfigureAwait(false);

                    if (outcome.Error is null)
                    {
                        var json = System.Text.Json.JsonSerializer.Serialize(outcome.Summary);
                        var packId = JsonNode.Parse(json)?["id"]?.GetValue<string>();
                        _registry.Complete(id, json, packId);
                        await CompleteJobAsync(id).ConfigureAwait(false);
                    }
                    else
                    {
                        _registry.Finish(id, outcome.Error);
                        await FailJobAsync(id, outcome.Error).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException)
                {
                    _registry.Finish(id, "البناء اتلغى");
                    await FailJobAsync(id, "البناء اتلغى").ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    logger.LogError(error, "Build {BuildId} threw outside its own guard", LogValue.Escape(id));
                    var sentence = "البناء وقف: " + error.GetType().Name + " — " + error.Message;
                    _registry.Finish(id, sentence);
                    await FailJobAsync(id, sentence).ConfigureAwait(false);
                }
                finally
                {
                    // A build that runs inside this process has no worker to give its slot back, so it is given back here, however the
                    // build ended. Without this the no-queue deployment would take a slot per build and never return one.
                    if (!string.IsNullOrWhiteSpace(request.AccountId))
                    {
                        using var scope = _scopes.CreateScope();
                        if (scope.ServiceProvider.GetService<SanfBox.Application.Settings.IAccountUsageStore>() is { } usage)
                        {
                            await usage
                                .ReleaseAsync(request.AccountId!, SanfBox.Application.Settings.AccountUsageWindow.Build, CancellationToken.None)
                                .ConfigureAwait(false);
                        }
                    }
                }
            },
            CancellationToken.None);

        return id;
    }

    /// <summary>What the endpoint needs to start a build, taken off the request before it returns.</summary>
    public sealed record BuildRequest(
        string? Channel,
        string? Store,
        int Days,
        int MaxPosts,
        bool ReadPictures,
        bool Force,
        string? BuildId,
        string? AccountId);

    /// <summary>
    /// Claims this build's job for this process. Called once when the build starts, so the lease rules that already protect
    /// a queued job - renew, complete and fail only by the holder - cover a build that runs inside the request process.
    /// </summary>
    public async Task ClaimAsync(string id, CancellationToken cancellationToken)
    {
        if (_queue is null || string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        await _queue
            .ClaimAsync(id, _worker, DateTimeOffset.UtcNow, TimeSpan.FromMinutes(15), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task CompleteJobAsync(string id)
    {
        if (_queue is null)
        {
            return;
        }

        await _queue.CompleteAsync(id, _worker, CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>The failure lands in the job's own last error, in the words the build would have shown.</summary>
    private async Task FailJobAsync(string id, string sentence)
    {
        if (_queue is null)
        {
            return;
        }

        await _queue.FailAsync(id, _worker, sentence, CancellationToken.None).ConfigureAwait(false);
    }
}
