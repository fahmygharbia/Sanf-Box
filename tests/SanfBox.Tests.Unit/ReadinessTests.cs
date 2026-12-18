using SanfBox.Api;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The readiness answer. The one that matters is the first: an instance with no database must never answer ready, because a
/// deployment check that believes it is the check that tells a customer the product is up.
/// </summary>
public sealed class ReadinessTests
{
    [Fact]
    public void AHealthyInstanceIsReadyAndSaysSo()
    {
        var answer = Readiness.Of(configured: true, databaseAnswers: true, packFolderWritable: true);

        Assert.True(answer.Ready);
        Assert.Equal("ready", answer.Status);
        Assert.Empty(answer.Reasons);
    }

    [Fact]
    public void NoDatabaseIsNotReadyEvenWhenEverythingElseIs()
    {
        var answer = Readiness.Of(configured: true, databaseAnswers: false, packFolderWritable: true);

        Assert.False(answer.Ready);
        Assert.Equal("not-ready", answer.Status);
        Assert.Contains(answer.Reasons, reason => reason.Contains("database", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, true, true, "settings")]
    [InlineData(true, false, true, "database")]
    [InlineData(true, true, false, "pack folder")]
    public void EachMissingPartIsNamedInTheAnswer(bool configured, bool database, bool packs, string named)
    {
        var answer = Readiness.Of(configured, database, packs);

        Assert.False(answer.Ready);
        Assert.Contains(answer.Reasons, reason => reason.Contains(named, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void EveryMissingPartIsListedTogetherSoOneRestartFixesAllOfThem()
    {
        var answer = Readiness.Of(configured: false, databaseAnswers: false, packFolderWritable: false);

        Assert.Equal(3, answer.Reasons.Count);
    }
}
