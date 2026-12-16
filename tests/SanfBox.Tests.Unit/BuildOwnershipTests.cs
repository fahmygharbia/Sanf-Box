using SanfBox.Api;

namespace SanfBox.Tests.Unit;

/// <summary>
/// A build belongs to the account that started it: progress, cancelling and the finished files are answered for that
/// account and nobody else. The routes ask this one question, so this is where the rule is pinned.
/// </summary>
public sealed class BuildOwnershipTests
{
    private static BuildProgressRegistry Registry() => new(TimeProvider.System);

    [Fact]
    public void TheAccountThatStartedTheBuildOwnsIt()
    {
        var registry = Registry();
        registry.Start("build-1", "account-a");

        Assert.True(registry.OwnedBy("build-1", "account-a"));
    }

    [Fact]
    public void AnotherAccountDoesNotOwnIt()
    {
        var registry = Registry();
        registry.Start("build-1", "account-a");

        Assert.False(registry.OwnedBy("build-1", "account-b"));
    }

    [Fact]
    public void AnIdNobodyStartedIsOwnedByNobody()
    {
        var registry = Registry();

        Assert.False(registry.OwnedBy("build-unknown", "account-a"));
        Assert.False(registry.OwnedBy("build-unknown", null));
    }

    [Fact]
    public void ABuildWithNoAccountIsNotOwnedByAnAccount()
    {
        // A build started without an account cannot be claimed by whoever asks first.
        var registry = Registry();
        registry.Start("build-1", null);

        Assert.False(registry.OwnedBy("build-1", "account-a"));
        Assert.False(registry.OwnedBy("build-1", null));
    }
}
