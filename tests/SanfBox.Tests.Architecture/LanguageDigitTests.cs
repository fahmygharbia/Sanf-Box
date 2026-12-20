using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace SanfBox.Tests.Architecture;

/// <summary>
/// A screen that has moved into both languages has to be in both languages all the way through, and the two ways it stops
/// being are both invisible in a build.
///
/// The first is a number printed through the old Arabic-only helper: the extract screen's Days box read ٢٠ in English mode
/// while every word around it was English, because the value was formatted with <c>arabicDigits</c> beside a catalogue that had
/// already been translated. Digits follow the interface language, so a screen that translates formats its numbers through
/// <c>LanguageService.number</c> and never through the Arabic-only helper.
///
/// The second is Arabic left in the screen itself: a placeholder, a label on an attribute, a sentence in the component that
/// never went into the catalogue. A picture taken in English mode is the only other thing that catches those, and nobody takes
/// one per commit. Comments are exempt - they are written for whoever reads the code, not for whoever reads the screen.
/// </summary>
public sealed class LanguageDigitTests
{
    private static readonly Regex Arabic = new(@"[\u0600-\u06FF]", RegexOptions.Compiled);
    private static readonly Regex HtmlComment = new(@"<!--.*?-->", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex BlockComment = new(@"/\*.*?\*/", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex LineComment = new(@"//[^\n]*", RegexOptions.Compiled);

    /// <summary>Every screen file, template and component, under the features and shells that draw the product.</summary>
    private static IEnumerable<string> ScreenFiles(string extension)
    {
        var root = Path.Combine(RepositoryRoot(), "frontend", "src", "app");
        foreach (var folder in new[] { "features", "shells", "shared" })
        {
            var directory = Path.Combine(root, folder);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*" + extension, SearchOption.AllDirectories))
            {
                yield return file;
            }
        }
    }

    /// <summary>A file counts as translated when it asks the catalogue for a string.</summary>
    private static bool Translates(string text) => text.Contains("language.t(", StringComparison.Ordinal);

    [Fact]
    public void ATranslatedScreenFormatsItsNumbersThroughTheLanguage()
    {
        var offenders = new List<string>();

        foreach (var file in ScreenFiles(".html").Concat(ScreenFiles(".ts")))
        {
            var text = File.ReadAllText(file);
            if (!Translates(text))
            {
                continue;
            }

            foreach (var line in text.Split('\n'))
            {
                var code = LineComment.Replace(line, string.Empty);
                if (code.Contains("arabicDigits", StringComparison.Ordinal))
                {
                    offenders.Add($"{Path.GetFileName(file)}: {code.Trim()}");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "a translated screen prints a number through the Arabic-only helper, so it stays in Arabic-Indic digits in English;"
                + " it formats numbers through LanguageService.number instead:" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void ATranslatedScreenHasNoArabicLeftInIt()
    {
        var offenders = new List<string>();

        foreach (var file in ScreenFiles(".html").Concat(ScreenFiles(".ts")))
        {
            var text = File.ReadAllText(file);
            if (!Translates(text))
            {
                continue;
            }

            // A comment is written for the person reading the code, and Arabic in it is not on anybody's screen.
            var code = LineComment.Replace(BlockComment.Replace(HtmlComment.Replace(text, string.Empty), string.Empty), string.Empty);

            foreach (var line in code.Split('\n'))
            {
                if (Arabic.IsMatch(line))
                {
                    offenders.Add($"{Path.GetFileName(file)}: {line.Trim()}");
                }
            }
        }

        Assert.True(
            offenders.Count == 0,
            "a screen that reads its words from the catalogue still has Arabic written into it, so the English screen shows it:"
                + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    /// <summary>
    /// Every key a screen asks the catalogue for has to be in the catalogue. A missing one is not a build error - the lookup
    /// answers with the key itself - so the screen simply prints "pack.title" where its heading should be, in both languages,
    /// and only a picture catches it. This check is that picture, taken once per commit.
    /// </summary>
    [Fact]
    public void EveryKeyAScreenAsksForIsInTheCatalogue()
    {
        var catalogue = File.ReadAllText(Path.Combine(RepositoryRoot(), "frontend", "src", "app", "core", "language.ts"));
        var asked = new Regex(@"language\.t\(\s*'(?<key>[^']+)'", RegexOptions.Compiled);
        var declared = new Regex(@"^\s*'(?<key>[^']+)':\s*\{", RegexOptions.Compiled | RegexOptions.Multiline);

        var known = declared.Matches(catalogue).Select(match => match.Groups["key"].Value).ToHashSet(StringComparer.Ordinal);
        Assert.True(known.Count > 50, $"the catalogue holds only {known.Count} keys, so this check is reading the wrong thing");

        var missing = new List<string>();
        foreach (var file in ScreenFiles(".html").Concat(ScreenFiles(".ts")))
        {
            foreach (Match match in asked.Matches(File.ReadAllText(file)))
            {
                var key = match.Groups["key"].Value;
                if (!known.Contains(key))
                {
                    missing.Add($"{Path.GetFileName(file)}: {key}");
                }
            }
        }

        Assert.True(
            missing.Count == 0,
            "a screen asks the catalogue for a key it does not hold, so that word prints as the key itself:"
                + Environment.NewLine + string.Join(Environment.NewLine, missing.Distinct()));
    }

    private static string RepositoryRoot([CallerFilePath] string caller = "")
    {
        var directory = new DirectoryInfo(Path.GetDirectoryName(caller)!);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SanfBox.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory!.FullName;
    }
}
