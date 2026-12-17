// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Dualsmith.Core;

/// <summary>The parts of GitHub's release response that are used.</summary>
public sealed class PublishedRelease
{
    [JsonPropertyName("tag_name")]
    public string? Tag { get; set; }

    [JsonPropertyName("body")]
    public string? Notes { get; set; }

    [JsonPropertyName("prerelease")]
    public bool IsTrial { get; set; }
}

/// <summary>A published version of the app.</summary>
/// <param name="Notes">Release notes as plain text.</param>
public sealed partial record AppRelease(Version Version, string Notes)
{
    private static readonly string[] Systems = ["Windows", "Linux", "Android"];

    /// <summary>Name of the current platform as used in the release notes.</summary>
    public static string ThisSystem => OperatingSystem.IsAndroid() ? "Android"
        : OperatingSystem.IsLinux() ? "Linux"
        : "Windows";

    /// <summary>
    /// Parses GitHub's response, newest release first. Skips pre-releases and releases whose notes say they are for
    /// other platforms only, for example "Only for: Linux, Android".
    /// </summary>
    /// <param name="system">See <see cref="ThisSystem"/>.</param>
    public static AppRelease[] In(string answer, string system) =>
    [
        .. from release in JsonSerializer.Deserialize(answer, AppJson.Default.PublishedReleaseArray) ?? []
            where !release.IsTrial
            let version = GetVersion(release.Tag ?? "")
            where version != null
            let notes = Plain(release.Notes ?? "")
            where IsFor(notes, system)
            orderby version descending
            select new AppRelease(version, Files().Replace(OnlyFor().Replace(notes, ""), "").Trim())
    ];

    // Notes without a system marker apply to every system.
    private static bool IsFor(string notes, string system)
    {
        var named = OnlyFor().Match(notes).Groups[1].Value
            .Split(',', StringSplitOptions.TrimEntries)
            .Intersect(Systems, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return named.Count == 0 || named.Contains(system, StringComparer.OrdinalIgnoreCase);
    }

    // "v1.2.0" is 1.2.0. Returns null if the tag is not a version.
    private static Version? GetVersion(string tag) => Homepage.Parse(tag.TrimStart('v', 'V').Split('-', '+')[0]);

    // Removes the Markdown syntax from the release notes.
    private static string Plain(string notes)
    {
        notes = Link().Replace(notes.ReplaceLineEndings("\n"), "$1");
        notes = Sign().Replace(notes, "");
        return ListItem().Replace(notes, "- ").Trim();
    }

    [GeneratedRegex(@"\[([^\]]+)\]\([^)\s]+\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"^#+[ \t]+|\*\*|`", RegexOptions.Multiline)]
    private static partial Regex Sign();

    [GeneratedRegex(@"^[ \t]*[*+-][ \t]+", RegexOptions.Multiline)]
    private static partial Regex ListItem();

    [GeneratedRegex("^Only for:(.*)$", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex OnlyFor();

    // Added by packaging/release/notes.ps1. The app updates itself, so nobody has to choose a file.
    [GeneratedRegex("^Download\n(- .*\n?)+", RegexOptions.Multiline)]
    private static partial Regex Files();
}
