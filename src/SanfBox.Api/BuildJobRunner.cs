using System.Text.Json;
using SanfBox.Application.Accounts;
using SanfBox.Application.Building;
using SanfBox.Application.Jobs;

namespace SanfBox.Api;

/// <summary>
/// Runs one leased build job: the same work the request path runs, driven from the job's own payload, because the request that
/// created it is gone. The build is registered in the progress registry under the job's id first, so the screen sees live
/// progress while a worker is running it, and the job's own row is what a restart falls back to when it is not.
/// </summary>
public sealed class BuildJobRunner
{
    private static readonly JsonSerializerOptions PayloadOptions = new(JsonSerializerDefaults.Web);

    private readonly IServiceScopeFactory _scopes;
    private readonly BuildProgressRegistry _registry;
    private readonly ILogger<BuildJobRunner> _logger;

    public BuildJobRunner(IServiceScopeFactory scopes, BuildProgressRegistry registry, ILogger<BuildJobRunner> logger)
    {
        _scopes = scopes;
        _registry = registry;
        _logger = logger;
    }

    /// <summary>
    /// The token a worker-held build runs under: the worker's own stopping token, plus the build's own so the cancel route -
    /// which calls the registry, not the queue - stops a build a worker is running exactly as it stops one a request started.
    /// </summary>
    public CancellationTokenSource Linked(string jobId, CancellationToken stopping)
    {
        _registry.Start(jobId, null);
        return CancellationTokenSource.CreateLinkedTokenSource(stopping, _registry.Token(jobId));
    }

    /// <summary>Runs the job and answers the sentence to record on failure, or null when it worked.</summary>
    public async Task<string?> RunAsync(JobRecord job, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(job);

        BuildPackRequestModel? request;
        try
        {
            request = string.IsNullOrWhiteSpace(job.Payload)
                ? null
                : JsonSerializer.Deserialize<BuildPackRequestModel>(job.Payload, PayloadOptions);
        }
        catch (JsonException error)
        {
            // A payload nobody can read is a failed job with a sentence a person can act on, not a crash in the worker.
            _logger.LogError(error, "Build job {JobId} carries a payload that does not parse", LogValue.Escape(job.Id));
            return "طلب البناء اللي في المهمة مش مقروء، فمينفعش يتنفذ.";
        }

        if (request is null || (string.IsNullOrWhiteSpace(request.Channel) && string.IsNullOrWhiteSpace(request.Store)))
        {
            return "المهمة مفيهاش لا قناة ولا متجر، فمفيش حاجة تتبني.";
        }

        // Null is a request that did not name a window, and it means the default - the same thing it means at the route, which
        // accepted this job in the first place. Reading it as zero made a build with no stated duration pass the route and then die
        // here with the 1-to-365 sentence, so a merchant saw a build that never finished. The route's in-process path was never
        // affected because it hands over the normalised window; only the queued path, which is the one a deployment runs, was wrong.
        var days = request.Days;
        var maxPosts = request.MaxPosts;
        if (!SanfBox.Domain.Posts.PackLimits.TryNormalise(days, maxPosts, out var windowDays, out var boundedPosts, out var refusal))
        {
            return refusal;
        }

        // The screen polls the job's id, so the live progress goes under that id while this worker holds it.
        _registry.Start(job.Id, job.AccountId);

        using var linked = Linked(job.Id, cancellationToken);
        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;

        try
        {
            var outcome = await PackBuild.RunAsync(
                request.Channel,
                request.Store,
                windowDays,
                boundedPosts,
                request.ReadPictures ?? true,
                request.Force ?? false,
                job.Id,
                services.GetRequiredService<BuildSanfBoxHandler>(),
                services.GetRequiredService<BuildStorePackHandler>(),
                services.GetRequiredService<PackStore>(),
                services,
                job.AccountId,
                services.GetService<IAccountStore>(),
                linked.Token).ConfigureAwait(false);

            if (outcome.Error is null)
            {
                var json = JsonSerializer.Serialize(outcome.Summary);
                var packId = System.Text.Json.Nodes.JsonNode.Parse(json)?["id"]?.GetValue<string>();
                _registry.Complete(job.Id, json, packId);
                return null;
            }

            _registry.Finish(job.Id, outcome.Error);
            return outcome.Error;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            _registry.Finish(job.Id, "البناء اتلغى");
            return "البناء اتلغى";
        }
        catch (Exception error)
        {
            _logger.LogError(error, "Build job {JobId} threw outside its own guard", LogValue.Escape(job.Id));
            var sentence = "البناء وقف: " + error.GetType().Name + " — " + error.Message;
            _registry.Finish(job.Id, sentence);
            return sentence;
        }
    }
}
