// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.RegularExpressions;
using Dualsmith.Core;
using Xunit;

namespace Dualsmith.Tests;

public partial class LocalizationTests
{
    [GeneratedRegex("""
        (?<=")[a-z]+\.[A-Z]\w*(?=")
        """)]
    private static partial Regex Key();

    // Text="{c:T Key=settings.Language}" or without "Key=", Title="settings.Data", Hint="settings.One, settings.Two".
    [GeneratedRegex(@"(?<=[""'=, ])[a-z]+\.[A-Z]\w*(?=[""'},])")]
    private static partial Regex KeyInXaml();

    [GeneratedRegex("""
        "[^"]*[А-Яа-яЁёІіЇїЄєҐґ][^"]*"
        """)]
    private static partial Regex TextInCode();

    [GeneratedRegex(@"\{(\d+)[^}]*\}")]
    private static partial Regex Placeholder();

    private static readonly List<(string Place, string Line)> Code = [.. ReadCode()];

    // The code of all apps, because they share the texts.
    private static IEnumerable<(string, string)> ReadCode()
    {
        foreach (var file in Repository.Sources(".cs", ".xaml"))
        {
            var number = 0;
            foreach (var line in File.ReadLines(file))
            {
                yield return ($"{Path.GetFileName(file)}:{++number}", line);
            }
        }
    }

    // Read entry by entry, because a dictionary would hide duplicate keys.
    private static List<(string Key, string Text)> Texts(string language)
    {
        using var file = Loc.Open(language);
        using var json = JsonDocument.Parse(file);
        return [.. json.RootElement.EnumerateObject().Select(p => (p.Name, p.Value.GetString()!))];
    }

    public static TheoryData<string> Languages => new(Loc.Codes);

    [Fact]
    public void NoHardcodedText() =>
        Assert.Empty(Code.Where(l => TextInCode().IsMatch(l.Line)).Select(l => $"{l.Place} {l.Line.Trim()}"));

    /// <summary>Finds missing and unused keys.</summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void KeysMatchCode(string language)
    {
        var used = Code.Where(l => !l.Line.TrimStart().StartsWith("//"))
            .SelectMany(l => (l.Place.Contains("xaml:") ? KeyInXaml() : Key()).Matches(l.Line))
            .Select(m => m.Value)
            .ToHashSet();
        var all = Texts(language).Select(t => t.Key).ToList();
        Assert.Empty(all.GroupBy(k => k).Where(g => g.Count() > 1).Select(g => g.Key));

        // Linux-only texts are next to the general ones.
        var forLinux = all.Where(k => k.EndsWith(Loc.ForLinux)).ToList();
        var keys = all.Except(forLinux).ToList();
        Assert.Empty(forLinux.Select(k => k[..^Loc.ForLinux.Length]).Except(keys));
        Assert.Empty(used.Except(keys));
        Assert.Equal(["@language"], keys.Except(used));
    }

    /// <summary>
    /// Groups must be contiguous, separated by an empty line and in the same order in all languages, so that files can
    /// be compared.
    /// </summary>
    [Theory]
    [MemberData(nameof(Languages))]
    public void TextsAreGrouped(string language)
    {
        static string Group(string key) => key.Split('.')[0];

        var keys = Texts(language).Select(t => t.Key).ToList();
        Assert.Equal(Texts("en").Select(t => t.Key), keys);

        var starts = keys.Where((key, i) => i == 0 || Group(key) != Group(keys[i - 1])).ToList();
        Assert.Empty(starts.GroupBy(Group).Where(g => g.Count() > 1).Select(g => g.Key));

        var lines = File.ReadAllLines(Repository.At("src", "Dualsmith.Core", "Locales", $"{language}.json"));
        Assert.All(
            starts.Skip(1), key => Assert.Equal("", lines[Array.FindIndex(lines, l => l.Contains($"\"{key}\"")) - 1]));

        foreach (var key in keys.Where(k => k.EndsWith(Loc.ForLinux)))
        {
            Assert.Equal(key[..^Loc.ForLinux.Length], keys[keys.IndexOf(key) - 1]);
        }
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void PlaceholdersMatch(string language)
    {
        static string Marks(string s) => string.Join(' ', Placeholder().Matches(s).Select(m => m.Value).Order());

        var english = Texts("en").ToDictionary(t => t.Key, t => t.Text);
        foreach (var (key, text) in Texts(language))
        {
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.Equal((key, Marks(english[key])), (key, Marks(text)));

            if (language == "en")
            {
                Assert.DoesNotContain(text, c => c is >= 'А' and <= 'ё');
            }

            if (language == "uk")
            {
                Assert.DoesNotContain(text, c => c is 'ы' or 'э' or 'ъ' or 'ё');
            }
        }
    }

    [Theory]
    [InlineData("Son : 5 %, prêt ?", "Son\u00A0: 5\u00A0%, prêt\u00A0?")]
    [InlineData("Sound: 5%, ready?", "Sound: 5%, ready?")]
    public void SymbolStaysWithWord(string text, string shown) => Assert.Equal(shown, Loc.UseNonBreakingSpaces(text));

    [Theory]
    [InlineData(false, "for all")]
    [InlineData(true, "for Linux")]
    public void PlatformTexts(bool isLinux, string text) =>
        Assert.Equal(
            new Dictionary<string, string> { ["a.One"] = text, ["a.Two"] = "same" },
            Loc.Choose(new() { ["a.One"] = "for all", ["a.One@linux"] = "for Linux", ["a.Two"] = "same" }, isLinux));

    [Fact]
    public void FilesAreLanguages() =>
        Assert.Equal(
            [
                ("de", "Deutsch"), ("en", "English"), ("es", "Español"), ("fr", "Français"),
                ("pl", "Polski"), ("ru", "Русский"), ("uk", "Українська")
            ],
            Loc.Languages);
}
