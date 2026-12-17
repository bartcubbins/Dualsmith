// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Controls;

/// <summary>
/// Approximates the Mica tint: a colour with the brightness of the theme, mostly covered by its grey.
/// </summary>
internal static class MicaColor
{
    // The tint colours and opacities of WinUI.
    private static (float Gray, float Cover) Theme(bool isDark) => isDark ? (0x20 / 255f, 0.8f) : (0xF3 / 255f, 0.5f);

    /// <summary>Applies the Mica tint to a wallpaper colour.</summary>
    public static Vector3 Tint(Vector3 color, bool isDark)
    {
        var (gray, cover) = Theme(isDark);
        var even = color + new Vector3(gray - Brightness(color));

        // Move out-of-range colours towards grey, which keeps the hue.
        float min = MathF.Min(even.X, MathF.Min(even.Y, even.Z)), max = MathF.Max(even.X, MathF.Max(even.Y, even.Z));
        var fits = 1f;

        if (min < 0)
        {
            fits = gray / (gray - min);
        }

        if (max > 1)
        {
            fits = MathF.Min(fits, (1 - gray) / (max - gray));
        }

        var middle = new Vector3(gray);
        return middle + (even - middle) * fits * (1 - cover);
    }

    private static float Brightness(Vector3 c) => 0.3f * c.X + 0.59f * c.Y + 0.11f * c.Z;
}
