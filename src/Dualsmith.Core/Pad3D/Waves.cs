// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Pad3D;

/// <summary>
/// Animated background lines used on the home page, in the tray popup and on pages without a controller. Must match the
/// implementation in Pad.hlsl.
/// </summary>
public static class Waves
{
    public const int Lines = 20;
    public const float LineWidth = 1.1f;

    /// <summary>Weaker behind the menu to keep the text readable.</summary>
    public const float BehindMenu = 0.42f;

    /// <summary>Strength without a controller, when text is shown in front of the waves.</summary>
    public const float WithoutPad = 0.55f;

    // Narrower windows show only a part of the ribbon.
    private const float MinWidth = 900;
    // Seconds.
    private const double Pause = 1 / 32.0, LongestStep = 0.2;

    // Used while the lightbar is off.
    private static readonly Vector3 Unlit = new Vector3(118, 160, 222) / 255;

    private static double _before;

    /// <summary>In seconds. Continues where it stopped when the page is opened again.</summary>
    public static float Time { get; private set; } = 40;

    /// <param name="now">Current time in seconds.</param>
    /// <returns>Whether the next frame is due.</returns>
    public static bool Step(double now)
    {
        var passed = now - _before;
        if (passed is >= 0 and < Pause) return false;

        _before = now;
        Time += (float)Math.Clamp(passed, 0, LongestStep);
        return true;
    }

    /// <summary>Height of a line at a position, 0..1 of the page.</summary>
    /// <param name="line">Position in the ribbon, -0.5..0.5.</param>
    public static float HeightAt(float x, float width, float line)
    {
        var u = x / MathF.Max(width, MinWidth);
        var slope = 0.15f * MathF.Sin(u * 4.1f - Time * 0.17f);
        var ripple = 0.04f * MathF.Sin(u * 8.7f + Time * 0.21f);
        var turn = MathF.Sin(u * 3.4f + Time * 0.13f);
        var own = 0.035f * MathF.Sin(u * 6 + line * 6 + Time * 0.19f);

        return 0.52f + slope + ripple + line * 0.46f * turn + own;
    }

    /// <summary>The outer lines are the weakest.</summary>
    public static float GetStrength(float line) => 0.3f - 0.42f * MathF.Abs(line);

    /// <summary>Lightbar colour, lighter on a dark page and deeper on a light one.</summary>
    /// <param name="light">0..1 per channel.</param>
    public static Vector3 GetColor(Vector3 light, bool isDark)
    {
        var lamp = Vector3.Clamp(light, Vector3.Zero, Vector3.One);
        var max = MathF.Max(lamp.X, MathF.Max(lamp.Y, lamp.Z));
        var color = max <= 0 ? Unlit : Vector3.Lerp(Unlit, lamp / max, MathF.Min(max * 4, 1));

        return isDark ? Vector3.Lerp(color, Vector3.One, 0.42f) : color * 0.8f;
    }
}
