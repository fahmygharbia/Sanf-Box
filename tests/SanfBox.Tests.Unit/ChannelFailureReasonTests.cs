using SanfBox.Api;
using SanfBox.Domain.Channels;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A refusal the screen can act on is a refusal with its own name. These tests exist because the route named only the
/// private case, and "the channel could not be read right now" arrived indistinguishable from "there is no such
/// channel" - the person was told to retry a channel that will never exist, or to check a name that was correct.
/// </summary>
public sealed class ChannelFailureReasonTests
{
    [Theory]
    [InlineData(ChannelLookupStatus.Private, "channel-private")]
    [InlineData(ChannelLookupStatus.Unavailable, "channel-unavailable")]
    [InlineData(ChannelLookupStatus.NotFound, "channel-not-found")]
    public void EveryRefusalHasItsOwnToken(ChannelLookupStatus status, string expected)
    {
        Assert.Equal(expected, ChannelFailureReason.For(status));
    }

    [Fact]
    public void AChannelThatWasFoundIsNotARefusal()
    {
        Assert.Null(ChannelFailureReason.For(ChannelLookupStatus.Found));
    }

    [Fact]
    public void NoTwoRefusalsShareAToken()
    {
        var tokens = new[] { ChannelLookupStatus.Private, ChannelLookupStatus.Unavailable, ChannelLookupStatus.NotFound }
            .Select(ChannelFailureReason.For)
            .ToArray();

        Assert.Equal(tokens.Length, tokens.Distinct(StringComparer.Ordinal).Count());
        Assert.All(tokens, token => Assert.False(string.IsNullOrWhiteSpace(token)));
    }
}
