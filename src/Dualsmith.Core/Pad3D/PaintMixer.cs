// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;

namespace Dualsmith.Pad3D;

/// <summary>Generates matching colour combinations.</summary>
public static class PaintMixer
{
    /// <summary>Second colour for a two-tone shell, a third of the way around the colour wheel.</summary>
    public static int Neighbor(int color)
    {
        var (hue, saturation, value) = Split(color);
        // Neutral colours have no hue to start from.
        return saturation < 0.15f
            ? FromHsv(0.6f, 0.75f, 0.9f)
            : FromHsv(hue + 0.16f, MathF.Max(saturation, 0.55f), MathF.Max(value, 0.6f));
    }

    /// <summary>Random skin.</summary>
    public static PadSkin Mix(Random random)
    {
        float Any(float from, float to) => from + (float)random.NextDouble() * (to - from);

        var finish = (PadFinish)random.Next(Enum.GetValues<PadFinish>().Length);
        var hue = Any(0, 1);
        var other = hue + Any(0.1f, 0.4f) * (random.Next(2) == 0 ? 1 : -1);
        var second = FromHsv(other, Any(0.6f, 0.95f), Any(0.75f, 1));
        // A fade from black looks best.
        var isDark = finish == PadFinish.Fade ? random.Next(3) > 0 : random.Next(8) == 0;
        var shell = isDark ? FromHsv(hue, 0.2f, 0.09f) : FromHsv(hue, Any(0.45f, 0.95f), Any(0.65f, 1));

        var black = FromHsv(hue, Any(0, 0.45f), Any(0.1f, 0.17f));
        // Black, a deep shade of the shell, a matching colour or nearly white.
        var center = random.Next(4) switch
        {
            0 => black,
            1 => FromHsv(hue, Any(0.6f, 0.9f), Any(0.3f, 0.45f)),
            2 => PadSkin.UsesSecond(finish) ? second : Neighbor(shell),
            _ => FromHsv(hue, Any(0, 0.12f), Any(0.85f, 0.95f))
        };
        // Always dark, so that the light symbols stay readable.
        var keys = isDark || random.Next(2) == 0 ? black : FromHsv(hue, 0.75f, 0.4f);
        var ink = FromHsv(isDark ? other : hue, Any(0.1f, 0.45f), 1);

        return new PadSkin("", "", shell, center, keys, ink, false, finish, PadSkin.UsesSecond(finish) ? second : 0)
        {
            Sticks = random.Next(2) == 0 ? keys : null
        };
    }

    private static (float Hue, float Saturation, float Value) Split(int color)
    {
        var c = PadSkin.Rgb(color);
        var max = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
        var range = max - MathF.Min(c.X, MathF.Min(c.Y, c.Z));
        if (range == 0) return (0, 0, max);

        var hue = max == c.X ? (c.Y - c.Z) / range
            : max == c.Y ? 2 + (c.Z - c.X) / range
            : 4 + (c.X - c.Y) / range;
        return (hue / 6, range / max, max);
    }

    // Hue: 0..1 with wrap-around: red, green and blue are at 0, 1/3 and 2/3.
    private static int FromHsv(float hue, float saturation, float value)
    {
        float Channel(float shift)
        {
            var at = (hue + shift) * 6 % 6;
            at = at < 0 ? at + 6 : at;
            return value * (1 - saturation * Math.Clamp(MathF.Min(at, 4 - at), 0, 1));
        }

        var c = Vector3.Clamp(new Vector3(Channel(5 / 6f), Channel(3 / 6f), Channel(1 / 6f)), Vector3.Zero, Vector3.One)
            * 255;
        return (int)MathF.Round(c.X) << 16 | (int)MathF.Round(c.Y) << 8 | (int)MathF.Round(c.Z);
    }
}
