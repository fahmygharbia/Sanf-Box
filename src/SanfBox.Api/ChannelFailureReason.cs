using SanfBox.Domain.Channels;

namespace SanfBox.Api;

/// <summary>
/// Why a build stopped reading a channel, as the screen reads it. One function for the whole enum: the route used to
/// name the private case and leave the other three as a null that meant "something else went wrong", so a channel that
/// was merely unreachable and a channel that does not exist arrived looking the same as a parse failure.
/// </summary>
public static class ChannelFailureReason
{
    /// <summary>The stable token for this status, or null when the status is not a refusal (a channel that was found).</summary>
    public static string? For(ChannelLookupStatus status) => status switch
    {
        ChannelLookupStatus.Private => "channel-private",
        ChannelLookupStatus.Unavailable => "channel-unavailable",
        ChannelLookupStatus.NotFound => "channel-not-found",
        _ => null,
    };
}
