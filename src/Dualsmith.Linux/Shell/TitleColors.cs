// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Drawing;
using Dualsmith.Core;
using Dualsmith.Platform;

namespace Dualsmith.Shell;

/// <summary>
/// Applies the app's colours to the KDE title bar through a colour scheme file. Other desktops ignore it. The title bar
/// is always opaque: KWin does not blur behind the Breeze decoration, so a transparent one would show the background
/// sharply (KDE 6.8).
/// </summary>
internal static class TitleColors
{
    private const string Property = "_KDE_NET_WM_COLOR_SCHEME";

    // Text colours of Windows: normal, and for the title of an inactive window.
    private static readonly Color
        TextOnLight = Color.FromArgb(0x1B, 0x1B, 0x1B),
        TextOnDark = Color.FromArgb(0xFF, 0xFF, 0xFF),
        FaintOnLight = Color.FromArgb(0x86, 0x86, 0x86),
        FaintOnDark = Color.FromArgb(0x87, 0x87, 0x87),
        CloseOnLight = Color.FromArgb(0xC4, 0x2B, 0x1C),
        CloseOnDark = Color.FromArgb(0xE8, 0x4A, 0x3C);

    private static string? _shown;

    /// <param name="active">Background of the title bar while the window is active.</param>
    /// <param name="inactive">Background while it is inactive.</param>
    public static void Show(IntPtr window, Color active, Color inactive, bool isLight)
    {
        if (!DesktopSettings.IsKde) return;

        // Use a separate file for each colour, because KDE caches them by file name.
        var name = $"title-{GetName(active)}-{GetName(inactive)}-{(isLight ? "light" : "dark")}.colors";
        var file = Path.Combine(Folder, name);
        if (file == _shown) return;

        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(file, Scheme(active, inactive, isLight));
            X11.SetText(window, Property, file);
            _shown = file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Falls back to the colours of the desktop.
            ErrorLog.Once("Title", ex);
        }
    }

    // The runtime directory, which is cleared when the user logs out.
    private static string Folder => Path.Combine(
        Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR") is { Length: > 0 } own ? own : Path.GetTempPath(),
        "dualsmith");

    /// <summary>Newer KDE versions read the title bar colours from "Header", older ones from "WM".</summary>
    internal static string Scheme(Color active, Color inactive, bool isLight)
    {
        var (text, faint, close) = isLight
            ? (TextOnLight, FaintOnLight, CloseOnLight)
            : (TextOnDark, FaintOnDark, CloseOnDark);
        return $"""
            [General]
            Name=Dualsmith

            [Colors:Window]
            {Set(active, text)}

            [Colors:Header]
            {Set(active, text)}

            [Colors:Header][Inactive]
            {Set(inactive, faint)}

            [WM]
            activeBackground={Numbers(active)}
            activeBlend={Numbers(active)}
            activeForeground={Numbers(text)}
            inactiveBackground={Numbers(inactive)}
            inactiveBlend={Numbers(inactive)}
            inactiveForeground={Numbers(faint)}

            """;

        string Set(Color back, Color front) => $"""
            BackgroundNormal={Numbers(back)}
            BackgroundAlternate={Numbers(back)}
            ForegroundNormal={Numbers(front)}
            ForegroundInactive={Numbers(faint)}
            ForegroundNegative={Numbers(close)}
            """;
    }

    private static string Numbers(Color c) => $"{c.R},{c.G},{c.B}";
    private static string GetName(Color c) => $"{c.R:x2}{c.G:x2}{c.B:x2}";
}
