// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.RegularExpressions;

namespace Dualsmith.Core;

/// <summary>
/// Reads the licence files in licenses\third-party for display in the app. Supports only the formatting used there.
/// </summary>
public static partial class Licenses
{
    /// <param name="Url">Null for plain text.</param>
    public sealed record Run(string Text, string? Url);

    /// <param name="IsLicense">A licence text with its own line breaks instead of a paragraph.</param>
    public sealed record Part(bool IsLicense, IReadOnlyList<Run> Runs);

    public sealed record Section(string Title, IReadOnlyList<Part> Parts);

    private static string Own => Path.Combine(AppContext.BaseDirectory, "licenses");

    public static string Folder => Path.Combine(Own, "third-party");

    /// <summary>Licence of the app itself.</summary>
    public static Section ReadOwn() =>
        ReadOwn(Path.Combine(Own, "ADDITIONAL-TERMS.txt"), Path.Combine(Own, "LICENSE.txt"));

    public static Section ReadOwn(string terms, string license) =>
        OwnFrom(File.ReadAllText(terms), File.ReadAllText(license));

    /// <summary>Same from strings, because Android has them as assets and not as files.</summary>
    public static Section OwnFrom(string terms, string license)
    {
        // The terms are plain text with hard line breaks, but the app shows paragraphs.
        var paragraphs = terms
            .ReplaceLineEndings("\n")
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            // The title.
            .Skip(1)
            .Select(p => Spaces().Replace(p, " ").Trim())
            .Select(p => new Part(false, Runs(Address().Replace(p, "[$1]($1)"))));
        var text = new Part(true, new[] { new Run(license.ReplaceLineEndings("\n"), null) });
        return new Section("Dualsmith", paragraphs.Append(text).ToArray());
    }

    public static IReadOnlyList<Section> ReadAll(string folder) =>
        From(Directory.EnumerateFiles(folder, "*.md").Select(File.ReadAllText));

    /// <summary>Sorted by name.</summary>
    public static IReadOnlyList<Section> From(IEnumerable<string> texts) =>
        texts
            .Select(Read)
            .OrderBy(s => s.Title.TrimStart('.'), StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static Section Read(string text)
    {
        var title = "";
        var parts = new List<Part>();
        List<string>? license = null;

        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith("```", StringComparison.Ordinal))
            {
                if (license != null)
                {
                    parts.Add(new Part(true, new[] { new Run(string.Join("\n", license), null) }));
                }

                license = license == null ? [] : null;
            }
            else if (license != null)
            {
                license.Add(line);
            }
            else if (line.StartsWith("# ", StringComparison.Ordinal))
            {
                title = line[2..].Trim();
            }
            else if (line.Trim() != "")
            {
                parts.Add(new Part(false, Runs(line)));
            }
        }

        return new Section(title, parts);
    }

    private static Run[] Runs(string line)
    {
        line = line.Replace("`", "");
        if (line.StartsWith("- ", StringComparison.Ordinal))
        {
            line = "• " + line[2..];
        }

        var runs = new List<Run>();
        var from = 0;

        foreach (Match link in Link().Matches(line))
        {
            if (link.Index > from)
            {
                runs.Add(new Run(line[from..link.Index], null));
            }

            runs.Add(new Run(link.Groups[1].Value, link.Groups[2].Value));
            from = link.Index + link.Length;
        }

        if (from < line.Length)
        {
            runs.Add(new Run(line[from..], null));
        }

        return [.. runs];
    }

    [GeneratedRegex(@"\[([^\]]+)\]\((https?://[^)\s]+)\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"<(https?://[^>\s]+)>")]
    private static partial Regex Address();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
