// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Runtime.CompilerServices;
using System.Xml.Linq;

namespace Dualsmith.Tests;

/// <summary>Access to the source files of the repository.</summary>
internal static class Repository
{
    public static readonly string[] Apps = ["Dualsmith.Windows", "Dualsmith.Linux", "Dualsmith.Android"];

    private static readonly string Root = Path.GetFullPath(Path.Combine(Here(), "..", ".."));

    private static string Here([CallerFilePath] string file = "") => Path.GetDirectoryName(file)!;

    public static string At(params string[] path) => Path.Combine([Root, .. path]);

    /// <summary>Source files of the shared code and the apps with these extensions, without build output.</summary>
    public static IEnumerable<string> Sources(params string[] extensions) =>
        from project in Apps.Prepend("Dualsmith.Core")
        from file in Directory.EnumerateFiles(At("src", project), "*", SearchOption.AllDirectories)
        where extensions.Contains(Path.GetExtension(file)) && !file.Contains(@"\obj\") && !file.Contains(@"\bin\")
        select file;

    /// <summary>Files of the Windows app that are linked in the Linux project.</summary>
    public static IEnumerable<string> SharedWithLinux()
    {
        const string windows = "$(Shared)";
        return XDocument.Load(At("src", "Dualsmith.Linux", "Dualsmith.Linux.csproj"))
            .Descendants()
            .Where(item => item.Name.LocalName is "Compile" or "Page")
            .SelectMany(item => GetFiles(item, "Include").Except(GetFiles(item, "Exclude")));

        static IEnumerable<string> GetFiles(XElement item, string attribute) =>
            from pattern in ((string?)item.Attribute(attribute) ?? "").Split(';')
            where pattern.StartsWith(windows, StringComparison.Ordinal)
            let path = At(["src", "Dualsmith.Windows", .. pattern[windows.Length..].Split('\\')])
            from file in Directory.EnumerateFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path))
            select file;
    }

    /// <summary>All files of the repository, without build output.</summary>
    public static IEnumerable<string> Files() => Walk(Root);

    private static IEnumerable<string> Walk(string folder) =>
        Directory.EnumerateDirectories(folder)
            .Where(f => Path.GetFileName(f) is var name
                && (name[0] != '.' || name == ".github")
                && name is not ("out" or "obj" or "bin" or "node_modules" or "dist"))
            .SelectMany(Walk)
            .Concat(Directory.EnumerateFiles(folder));
}
