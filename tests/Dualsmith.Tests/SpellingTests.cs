// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>Texts, documents and comments must use British spelling. Identifiers follow .NET.</summary>
public partial class SpellingTests
{
    private static readonly string[] Kinds =
    [
        ".cs", ".csproj", ".frag", ".hlsl", ".html", ".iss", ".json", ".md", ".props", ".ps1", ".py", ".sh",
        ".vert", ".xaml", ".yml",
    ];

    /// <summary>Common American spellings.</summary>
    [GeneratedRegex(
        @"\b(colors?|colored|coloring|colorful|gray|centers?|centered|(behavi|fav|neighb)or\w*|licenses?|catalogs?"
            + @"|(cancel|bevel|label|model)(ed|ing)|analog|artifacts?|toward|afterward|judgment|(centi|milli)meters?"
            + @"|\w*(organ|equal|recogn|maxim|minim|initial|synchron|optim|normal|serial|custom|summar|util)"
            + @"iz(e|ing|ation)\w*)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex American();

    /// <summary>Parts that are not prose: code, paths, URLs, attributes and foreign names.</summary>
    [GeneratedRegex(
        """`[^`]*`|<c>.*?</c>|\]\([^)]*\)|[\w-]+="[^"]*"|--?[\w-]+=\S+|[\w.-]*[/\\][\w/\\.:-]+|\w+\.\w+|#\w+"""
            + "|SPDX-.*|Partner Center|General Public License")]
    private static partial Regex Names();

    [GeneratedRegex(@"(^|\s)(//+|#|;|<!--)\s(?<text>.*)$")]
    private static partial Regex Comment();

    [GeneratedRegex("""^\s*"[^"]+": "(?<text>.*)",?$""")]
    private static partial Regex Entry();

    private static string Prose(string file, string line)
    {
        var text = Path.GetExtension(file) switch
        {
            ".md" => line,
            ".json" => Entry().Match(line).Groups["text"].Value,
            _ => Comment().Match(line).Groups["text"].Value,
        };

        return Names().Replace(text, " ");
    }

    [Fact]
    public void EnglishIsBritish()
    {
        var others = new[]
        {
            Repository.At("licenses"), // third-party texts
            Repository.At("models reference"),
            Repository.At("vendor"),
        };
        var found =
            from file in Repository.Files()
            where Kinds.Contains(Path.GetExtension(file)) && !others.Any(file.StartsWith) && file != Here()
            where Path.GetFileName(Path.GetDirectoryName(file)) != "Locales" || Path.GetFileName(file) == "en.json"
            // The store texts continue in other languages after the English ones.
            from line in File.ReadLines(file).TakeWhile(l => !Cyrillic().IsMatch(l)).Index()
            from word in American().Matches(Prose(file, line.Item))
            select $"{Path.GetRelativePath(Repository.At(), file)}:{line.Index + 1} {word.Value}";

        Assert.Empty(found);
    }

    [Theory]
    [InlineData("a.cs", "    var color = Color.Red; // the color of the light", 1)]
    [InlineData("a.cs", "    /// <param name=\"Color\">See `Color` and BodyColor.</param>", 0)]
    [InlineData("a.md", "The center, see [the license](LICENSE) in licenses/third-party.", 2)]
    [InlineData("en.json", "  \"lighting.Color\": \"Solid color\",", 1)]
    public void OnlyProseCounts(string file, string line, int found) =>
        Assert.Equal(found, American().Count(Prose(file, line)));

    // Folders with translations.
    private static readonly string[] Translated =
    [
        "Dualsmith.iss", "LocalizationTests.cs", "ru.json", "uk.json",
    ];

    [GeneratedRegex(@"\p{IsCyrillic}")]
    private static partial Regex Cyrillic();

    [Fact]
    public void OnlyTranslationsUseOtherLanguages()
    {
        var reference = Repository.At("models reference");
        var found =
            from file in Repository.Files()
            where Kinds.Contains(Path.GetExtension(file)) && !file.StartsWith(reference)
            where !Translated.Contains(Path.GetFileName(file))
            from line in File.ReadLines(file).Index()
            where Cyrillic().IsMatch(line.Item)
            select $"{Path.GetRelativePath(Repository.At(), file)}:{line.Index + 1}";

        Assert.Empty(found);
    }

    private static string Here([CallerFilePath] string file = "") => file;
}
