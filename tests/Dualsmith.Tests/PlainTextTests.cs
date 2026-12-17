// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.RegularExpressions;
using Xunit;

namespace Dualsmith.Tests;

/// <summary>
/// Files must use plain quotes, hyphens, three dots and regular spaces instead of their typographic variants. Symbols
/// such as arrows, controller buttons and degrees are allowed.
/// </summary>
public partial class PlainTextTests
{
    private static readonly string[] Kinds =
    [
        ".appxmanifest", ".conf", ".cs", ".csproj", ".css", ".desktop", ".frag", ".hlsl", ".html", ".iss",
        ".js", ".json", ".manifest", ".md", ".mjs", ".props", ".ps1", ".py", ".resw", ".rules", ".sh", ".slnx",
        ".svg", ".targets", ".txt", ".vert", ".vue", ".xaml", ".xml", ".yml",
    ];

    // Curly, low and angle quotes, an accent as an apostrophe, the minus sign, long dashes, the ellipsis character,
    // ligatures, and all special spaces including zero-width ones.
    [GeneratedRegex(@"[\u00A0\u00AB\u00AD\u00B4\u00BB\u02BC\u2000-\u2021\u2023-\u206F\u2212\u3000\uFB00-\uFB06\uFEFF]")]
    private static partial Regex Typographic();

    [Fact]
    public void FilesUsePlainText()
    {
        // Third-party licences must not be modified.
        var others = Repository.At("licenses", "third-party");
        var found =
            from file in Repository.Files()
            where Kinds.Contains(Path.GetExtension(file)) && !file.StartsWith(others)
            from line in File.ReadLines(file).Index()
            from sign in Typographic().Matches(line.Item)
            select $"{Path.GetRelativePath(Repository.At(), file)}:{line.Index + 1} U+{(int)sign.Value[0]:X4}";

        Assert.Empty(found);
    }

    [Theory]
    [InlineData("\u2019")]
    [InlineData("\u201C")]
    [InlineData("\u00AB")]
    [InlineData("\u2013")]
    [InlineData("\u2014")]
    [InlineData("\u2026")]
    [InlineData("\u00A0")]
    [InlineData("\u200B")]
    public void FindsTypographicCharacters(string sign) => Assert.Matches(Typographic(), sign);

    [Theory]
    [InlineData("' \" - ... %")]
    [InlineData("\u00B0 \u2192 \u2715 \u00B7 \u2022 \u00D7")]
    public void AllowsOtherSymbols(string text) => Assert.DoesNotMatch(Typographic(), text);
}
