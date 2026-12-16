using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace SanfBox.Api;

/// <summary>
/// The build's own channel. The server pushes each stage as it happens instead of the screen asking every
/// two seconds, and a connection can only follow a build that its own account started.
/// </summary>
[Authorize]
public sealed class BuildHub : Hub
{
    private readonly BuildProgressRegistry _registry;

    public BuildHub(BuildProgressRegistry registry) => _registry = registry;

    /// <summary>The group one build's updates go to, so two people watching two builds never cross.</summary>
    public static string GroupFor(string buildId) => "build:" + buildId;

    /// <summary>
    /// Follows one build. An account that did not start it gets nothing: no error to probe with, no state,
    /// and no place in the group where the stages would arrive.
    /// </summary>
    public async Task Subscribe(string buildId)
    {
        if (string.IsNullOrWhiteSpace(buildId))
        {
            return;
        }

        var account = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!_registry.OwnedBy(buildId, account))
        {
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, GroupFor(buildId)).ConfigureAwait(false);

        // The state as it stands, so a screen that joins late is not blind until the next stage.
        var snapshot = _registry.Read(buildId);
        if (snapshot is not null)
        {
            await Clients.Caller.SendAsync("progress", buildId, BuildProgressRegistry.Wire(snapshot)).ConfigureAwait(false);
        }
    }

    /// <summary>Stops following one build, so a closed panel leaves nothing behind on the connection.</summary>
    public Task Unsubscribe(string buildId) =>
        string.IsNullOrWhiteSpace(buildId)
            ? Task.CompletedTask
            : Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupFor(buildId));
}
