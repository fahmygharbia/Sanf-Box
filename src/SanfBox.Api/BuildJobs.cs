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

    public BuildJobs(IServiceScopeFactory scopes, BuildProgressRegistry registry, ILoggerFactory loggers)
    {
        _scopes = scopes;
        _registry = registry;
        _loggers = loggers;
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
                    }
                    else
                    {
                        _registry.Finish(id, outcome.Error);
                    }
                }
                catch (OperationCanceledException)
                {
                    _registry.Finish(id, "البناء اتلغى");
                }
                catch (Exception error)
                {
                    logger.LogError(error, "Build {BuildId} threw outside its own guard", id);
                    _registry.Finish(id, "البناء وقف: " + error.GetType().Name + " — " + error.Message);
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
}
