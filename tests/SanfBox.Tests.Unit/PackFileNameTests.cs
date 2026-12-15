using System.Text.RegularExpressions;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The name a file arrives with, which is the only thing a person sees before they open it.
/// </summary>
public sealed class PackFileNameTests
{
    private static readonly DateTimeOffset When = new(2026, 12, 15, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void TheSourceNameIsKeptAndTheDateFollowsIt()
    {
        var name = SanfBox.Api.PackFileName.For("متجر النور للأقمشة", When, "docx");

        Assert.StartsWith("متجر النور للأقمشة ", name, StringComparison.Ordinal);
        Assert.Matches(new Regex(@"\d{4}-\d{2}-\d{2}\.docx$"), name);
    }

    [Theory]
    [InlineData("متجر/النور: للأقمشة")]
    [InlineData("متجر\\النور*للأقمشة?")]
    [InlineData("متجر <النور> | للأقمشة")]
    public void NothingAFilesystemRefusesSurvives(string source)
    {
        var name = SanfBox.Api.PackFileName.For(source, When, "pdf");

        Assert.DoesNotContain('/', name);
        Assert.DoesNotContain('\\', name);
        Assert.DoesNotContain(':', name);
        Assert.DoesNotContain('*', name);
        Assert.DoesNotContain('?', name);
        Assert.DoesNotContain('<', name);
        Assert.DoesNotContain('>', name);
        Assert.DoesNotContain('|', name);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("///")]
    public void AMissingSourceStillGivesAReadableName(string? source)
    {
        var name = SanfBox.Api.PackFileName.For(source, When, "docx");

        Assert.StartsWith("ملف المنتجات ", name, StringComparison.Ordinal);
        Assert.EndsWith(".docx", name, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongNameIsCutBeforeTheDate()
    {
        var name = SanfBox.Api.PackFileName.For(new string('ا', 200), When, "docx");

        Assert.True(name.Length < 100, name);
        Assert.EndsWith(".docx", name, StringComparison.Ordinal);
    }
}
