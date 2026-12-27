using System.Text.Json;
using System.Text.RegularExpressions;
using CounterStrikeSharp.API.Core.Translations;

namespace GameModeManager.Tests.Lang;

// GameModeManager's lang/<code>.json. CounterStrikeSharp swaps the colour tags ({GREEN} ...) and then always runs
// string.Format, so a tag it doesn't know, a stray brace or an argument English doesn't pass throws in game, where the
// player sees nothing. .github/scripts/check-translations.ps1 checks the same in CI without building.
public class TranslationTests
{
    private static readonly Regex Argument = new(@"\{(\d+)[^{}]*\}", RegexOptions.Compiled);

    private static string Folder
    {
        get
        {
            for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder != null; folder = folder.Parent)
                if (File.Exists(Path.Combine(folder.FullName, "GameModeManager.sln")))
                    return Path.Combine(folder.FullName, "src", "GameModeManager", "lang");
            throw new DirectoryNotFoundException("GameModeManager.sln isn't above " + AppContext.BaseDirectory);
        }
    }

    public static IEnumerable<object[]> Languages() =>
        Directory.GetFiles(Folder, "*.json").Select(path => new object[] { Path.GetFileNameWithoutExtension(path) }).OrderBy(l => (string)l[0], StringComparer.Ordinal);

    private static List<KeyValuePair<string, string>> Read(string language)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, language + ".json")));
        return document.RootElement.EnumerateObject().Select(p => new KeyValuePair<string, string>(p.Name, p.Value.GetString()!)).ToList();
    }

    private static HashSet<int> Arguments(string text) => Argument.Matches(text).Select(m => int.Parse(m.Groups[1].Value)).ToHashSet();

    [Fact]
    public void ThereAre13Languages() => Assert.Equal(13, Languages().Count());

    [Theory]
    [MemberData(nameof(Languages))]
    public void HasEnglishsKeysOnce(string language)
    {
        var english = Read("en").Select(p => p.Key).ToHashSet();
        List<string> keys = Read(language).Select(p => p.Key).ToList();
        Assert.Empty(keys.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key));
        Assert.Empty(english.Except(keys));   // Missing
        Assert.Empty(keys.Except(english));   // Not in English
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void FormatsAsCounterStrikeSharpDoes(string language)
    {
        var english = Read("en").ToDictionary(p => p.Key, p => p.Value);
        var problems = new List<string>();
        foreach (var (key, text) in Read(language))
        {
            if (!english.TryGetValue(key, out string? source))
                continue;
            if (!Arguments(text).SetEquals(Arguments(source)))
                problems.Add($"{key}: uses arguments {{{string.Join("}, {", Arguments(text).Order())}}}, English {{{string.Join("}, {", Arguments(source).Order())}}}");
            object[] arguments = Enumerable.Range(0, Arguments(source).DefaultIfEmpty(-1).Max() + 1).Select(i => (object)$"<{i}>").ToArray();
            try
            {
                string.Format(text.ReplaceColorTags(), arguments);
            }
            catch (FormatException error)
            {
                problems.Add($"{key}: {error.Message}");
            }
        }
        Assert.True(problems.Count == 0, $"{language}.json:\n" + string.Join("\n", problems));
    }

    // Colour tags in any case are swapped; a misspelt one would throw above
    [Fact]
    public void SwapsColourTagsInAnyCase()
    {
        Assert.Equal(" \u0004Hi\u0001", "{GREEN}Hi{default}".ReplaceColorTags());
        Assert.Throws<FormatException>(() => string.Format("{GREN}Hi".ReplaceColorTags()));
    }
}
