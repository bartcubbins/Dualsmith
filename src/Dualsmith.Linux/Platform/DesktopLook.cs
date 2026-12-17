// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Windows.UI;
using Windows.UI.ViewManagement;

namespace Dualsmith.Platform;

/// <summary>Colours of the desktop.</summary>
internal static class DesktopLook
{
    private static readonly UISettings Colors = new();

    public static bool IsLight => Colors.GetColorValue(UIColorType.Background).R > 128;

    /// <summary>
    /// Applies the desktop's accent colour, as Uno only provides the default one of Windows. Call before the first
    /// window is created.
    /// </summary>
    /// <param name="known">Colour from the background process, see <see cref="DesktopColors.Accent"/>.</param>
    public static void ApplyAccent(ResourceDictionary app, string? known)
    {
        // In milliseconds, blocks the startup.
        const int patience = 300;
        try
        {
            if (known == null)
            {
                var question = Task.Run(DesktopColors.QueryAccent);
                known = question.Wait(patience) ? question.Result : "";
            }

            if (DesktopColors.ReadAccent(known) is not { } chosen) return;

            var accent = Color.FromArgb(255, chosen.R, chosen.G, chosen.B);
            app["SystemAccentColor"] = accent;
            // WinUI derives its brushes from these. The light shades are used in the dark theme.
            for (var step = 1; step <= 3; step++)
            {
                app[$"SystemAccentColorLight{step}"] = Mix(accent, 255, step * 0.2);
                app[$"SystemAccentColorDark{step}"] = Mix(accent, 0, step * 0.2);
            }
        }
        catch (AggregateException)
        {
            // Not supported by this desktop.
        }
    }

    private static Color Mix(Color color, byte with, double part)
    {
        return Color.FromArgb(255, Of(color.R), Of(color.G), Of(color.B));

        byte Of(byte own) => (byte)Math.Round(own + (with - own) * part);
    }
}
