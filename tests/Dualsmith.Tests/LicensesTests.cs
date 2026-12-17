// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Xunit;

namespace Dualsmith.Tests;

public class LicensesTests
{
    private static readonly string Folder = Repository.At("licenses", "third-party");

    [Fact]
    public void ParsesLinksAndLicenses()
    {
        var section =
            Licenses.Read("# Lib\n\n- [Lib](https://example.com/a) by `me`\n\n```text\n  one\n\n# two\n```\n");
        Assert.Equal("Lib", section.Title);
        Assert.Equal(
            [new("\u2022 ", null), new("Lib", "https://example.com/a"), new(" by me", null)], section.Parts[0].Runs);
        Assert.True(section.Parts[1].IsLicense);
        Assert.Equal("  one\n\n# two", section.Parts[1].Runs[0].Text);
    }

    [Fact]
    public void AppLicenseIsIncluded()
    {
        var own = Licenses.ReadOwn(Repository.At("ADDITIONAL-TERMS"), Repository.At("LICENSE"));

        Assert.Equal("Dualsmith", own.Title);
        Assert.Contains("Pavlo Dubrova (Cubbins)", own.Parts[0].Runs[0].Text);
        Assert.Contains("GNU GENERAL PUBLIC LICENSE", own.Parts.Single(p => p.IsLicense).Runs[0].Text);
        Assert.Contains(own.Parts[1].Runs, r => r.Url == "https://www.gnu.org/licenses/gpl-3.0.html");
        Assert.Contains(own.Parts, p => p.Runs[0].Text.Contains("the icon of the app for a modified version. A"));
    }

    [Fact]
    public void SourceFilesHaveLicenseHeader()
    {
        string[] folders = ["src", "tests", "tools", "packaging", "design"];
        string[] kinds =
        [
            ".cs", ".xaml", ".vert", ".frag", ".hlsl", ".html", ".ps1", ".iss", ".csproj", ".props",
            ".rules", ".conf"
        ];
        // Some files must start with a specific line, such as "#version".
        const int lines = 3;

        var without = folders
            .SelectMany(f => Directory.EnumerateFiles(Repository.At(f), "*", SearchOption.AllDirectories))
            .Where(f => kinds.Contains(Path.GetExtension(f)))
            .Where(f => !File.ReadLines(f).Take(lines).Any(l => l.Contains("SPDX-License-Identifier: GPL-3.0-only")));

        Assert.Empty(without);
    }

    [Fact]
    public void ComponentsHaveLicenses()
    {
        var all = Licenses.ReadAll(Folder);
        Assert.Equal(
            [
                "3D model of the controller", "DS5Dongle", "dualsense-tester", "dualshock-tools",
                "Geist", "Geist Mono", ".NET", "Opus", "SAxense",
                "Windows App SDK", "ZXing.Net"
            ],
            all.Select(s => s.Title));

        var onLinux = Licenses.ReadAll(Path.Combine(Folder, "linux"));
        Assert.Equal(
            ["AppImage runtime", "Silk.NET", "SkiaSharp", "Tmds.DBus", "Uno Platform"], onLinux.Select(s => s.Title));

        var onPhone = Licenses.ReadAll(Path.Combine(Folder, "android"));
        Assert.Equal(["AndroidX, Material and Kotlin"], onPhone.Select(s => s.Title));

        foreach (var section in all.Concat(onLinux).Concat(onPhone))
        {
            Assert.Contains(section.Parts, p => p.IsLicense && p.Runs[0].Text.Length > 500);
            Assert.Contains(section.Parts, p => !p.IsLicense && p.Runs.Any(r => r.Url != null));
            Assert.DoesNotContain(section.Parts.Where(p => !p.IsLicense).SelectMany(p => p.Runs), r =>
                r.Text.Contains("](") || r.Text.Contains("```"));
        }
    }
}
