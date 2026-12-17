// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Platform;

/// <summary>Finds the wallpaper of KDE Plasma. Other desktops are not supported.</summary>
internal static class Wallpaper
{
    private const string Images = "org.kde.image", Slides = "org.kde.slideshow";

    private static string Settings => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "plasma-org.kde.plasma.desktop-appletsrc");

    /// <param name="shape">Aspect ratio of the screen.</param>
    /// <returns>Path of the picture, null if there is none or only a colour.</returns>
    public static string? Find(int screen, double shape, bool isDark)
    {
        try
        {
            return File.Exists(Settings) && Read(File.ReadLines(Settings), screen) is { } place
                ? PictureIn(place, shape, isDark)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Wallpaper from the Plasma settings for this screen, or for any other as a fallback.</summary>
    internal static string? Read(IEnumerable<string> lines, int screen)
    {
        Dictionary<string, Dictionary<string, string>> groups = [];
        Dictionary<string, string> group = [];

        foreach (var line in lines)
        {
            if (line.StartsWith('['))
            {
                groups[line] = group = [];
            }
            else if (line.IndexOf('=') is var at and > 0)
            {
                group[line[..at]] = line[(at + 1)..];
            }
        }

        string? other = null;
        foreach (var (name, desktop) in groups)
        {
            // Panels are listed too, but have no wallpaper.
            var plugin = desktop.GetValueOrDefault("wallpaperplugin");
            if (plugin is not (Images or Slides)
                || !groups.TryGetValue($"{name}[Wallpaper][{plugin}][General]", out var wallpaper)
                || wallpaper.GetValueOrDefault("Image") is not { Length: > 0 } image)
            {
                continue;
            }

            if (desktop.GetValueOrDefault("lastScreen") == $"{screen}") return image;

            other ??= image;
        }

        return other;
    }

    /// <summary>Resolves a wallpaper, which can be a file or a folder with several aspect ratios.</summary>
    internal static string? PictureIn(string place, double shape, bool isDark)
    {
        var path = Uri.TryCreate(place, UriKind.Absolute, out var uri) && uri.IsFile ? uri.LocalPath : place;
        if (File.Exists(path)) return path;

        var images = Path.Combine(path, "contents", "images");
        if (isDark && Directory.Exists(images + "_dark"))
        {
            images += "_dark";
        }

        // It will be blurred, so the smallest one with a matching aspect ratio is sufficient.
        return Directory.Exists(images)
            ? Directory.EnumerateFiles(images)
                .Select(file => (File: file, Size: SizeIn(Path.GetFileNameWithoutExtension(file))))
                .OrderBy(p => p.Size is var (w, h) ? Math.Round(Math.Abs(Math.Log(w / h / shape)), 1) : double.MaxValue)
                .ThenBy(p => p.Size?.Width)
                .FirstOrDefault().File
            : null;
    }

    // The file names contain the size, for example "1920x1080".
    private static (double Width, double Height)? SizeIn(string name) =>
        name.Split('x') is [var w, var h] && int.TryParse(w, out var width) && int.TryParse(h, out var height)
            && width > 0 && height > 0
            ? (width, height)
            : null;
}
