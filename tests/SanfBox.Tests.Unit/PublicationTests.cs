using SanfBox.Domain.Publishing;

namespace SanfBox.Tests.Unit;


/// <summary>
/// The gate the owner decided on 17 December: the link alone opens nothing, a short operator-issued code does, a wrong code is
/// refused without saying whether the publication exists, and a regenerated code kills the one before it.
/// </summary>
public sealed class PublicationCodeTests
{
    private static readonly DateTimeOffset Published = new(2026, 12, 17, 18, 0, 0, TimeSpan.Zero);

    private static Publication NewPublication() =>
        Publication.Publish("token-1", "account-1", "draft-1", version: 2, Published);

    [Fact]
    public void ACodeIsEightCharactersFromAnAlphabetNobodyCanMisread()
    {
        var code = Publication.NewCode();

        Assert.Equal(8, code.Length);
        const string alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        Assert.All(code, character => Assert.Contains(character, alphabet));
        Assert.DoesNotContain(code, "0OI1", StringComparison.Ordinal);
        Assert.NotEqual(code, Publication.NewCode());
    }

    [Fact]
    public void ALinkWithNoCodeOpensNothingAndTheCodeIsNotStoredInTheClear()
    {
        var bare = NewPublication();
        Assert.Null(bare.CodeHash);
        Assert.False(bare.MatchesCode("anything"));

        var code = Publication.NewCode();
        var gated = bare.WithCode(code, Published);

        Assert.NotEqual(code, gated.CodeHash);
        Assert.Equal(64, gated.CodeHash!.Length);
        Assert.True(gated.MatchesCode(code));
        Assert.True(gated.MatchesCode(code.ToLowerInvariant()));
        Assert.True(gated.MatchesCode($"  {code}  "));
        Assert.False(gated.MatchesCode("WRONGCODE"));
        Assert.False(gated.MatchesCode(null));
        Assert.False(gated.MatchesCode(""));
    }

    [Fact]
    public void ARegeneratedCodeKillsTheOneBeforeIt()
    {
        var first = Publication.NewCode();
        var second = Publication.NewCode();
        var gated = NewPublication().WithCode(first, Published);
        var replaced = gated.WithCode(second, Published.AddHours(1));

        Assert.False(replaced.MatchesCode(first));
        Assert.True(replaced.MatchesCode(second));
        Assert.Equal(Published.AddHours(1), replaced.CodeIssuedAt);
    }

    [Fact]
    public void WithdrawingALinkStillWinsOverACorrectCode()
    {
        var code = Publication.NewCode();
        var withdrawn = NewPublication().WithCode(code, Published).Unpublish(Published.AddHours(2));

        // The code is right and the link is still dead: the gate is a door, not a resurrection.
        Assert.True(withdrawn.MatchesCode(code));
        Assert.Equal(PublicationState.Unpublished, withdrawn.StateAt(Published.AddHours(3)));
    }
}
