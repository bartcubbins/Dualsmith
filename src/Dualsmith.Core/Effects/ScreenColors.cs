// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Effects;

/// <summary>
/// Picks a lightbar colour from screen captures. Saturated areas count more, because the average of a screen is almost
/// always grey. Changes are smoothed, and slowed down while the screen flashes.
/// </summary>
public sealed class ScreenColors
{
    // Seconds.
    private const double Quick = 0.15, Slow = 0.55;
    private (double R, double G, double B) _now, _wanted;
    // Recent amount of change, 1 = one change from black to white.
    private double _unrest;

    public (byte R, byte G, byte B) Now =>
        ((byte)Math.Round(255 * _now.R), (byte)Math.Round(255 * _now.G), (byte)Math.Round(255 * _now.B));

    /// <param name="bgra">Pixels of a small picture, 4 bytes each.</param>
    /// <param name="stride">Row pitch in bytes.</param>
    public void Analyze(ReadOnlySpan<byte> bgra, int width, int height, int stride)
    {
        double r = 0, g = 0, b = 0, weights = 0, light = 0;
        for (var y = 0; y < height; y++)
        {
            var row = bgra.Slice(y * stride, width * 4);
            for (var x = 0; x < row.Length; x += 4)
            {
                double pb = row[x] / 255.0, pg = row[x + 1] / 255.0, pr = row[x + 2] / 255.0;
                var max = Math.Max(pr, Math.Max(pg, pb));
                var weight = 0.15 + max - Math.Min(pr, Math.Min(pg, pb));
                // Average the squares, which is close to linear light.
                r += weight * pr * pr;
                g += weight * pg * pg;
                b += weight * pb * pb;
                weights += weight;
                light += max;
            }
        }

        if (weights == 0) return;

        SetTarget(Saturate(
            Math.Sqrt(r / weights),
            Math.Sqrt(g / weights),
            Math.Sqrt(b / weights),
            Math.Min(1, 1.5 * light / (width * height))));
    }

    // Increases the saturation and keeps hue and brightness.
    private static (double R, double G, double B) Saturate(double r, double g, double b, double level)
    {
        var white = 0.6 * Math.Min(r, Math.Min(g, b));
        var max = Math.Max(r, Math.Max(g, b)) - white;
        if (max <= 0 || level < 0.03) return default;
        return (level * (r - white) / max, level * (g - white) / max, level * (b - white) / max);
    }

    private void SetTarget((double R, double G, double B) color)
    {
        _unrest += Math.Max(
            Math.Abs(color.R - _wanted.R), Math.Max(Math.Abs(color.G - _wanted.G), Math.Abs(color.B - _wanted.B)));
        _wanted = color;
    }

    /// <summary>Advances the animation.</summary>
    public void Move(double seconds)
    {
        var near = 1 - Math.Exp(-seconds / (Quick + (Slow - Quick) * Math.Clamp(_unrest - 1, 0, 1)));
        _unrest *= Math.Exp(-seconds);
        _now.R += (_wanted.R - _now.R) * near;
        _now.G += (_wanted.G - _now.G) * near;
        _now.B += (_wanted.B - _now.B) * near;
    }
}
