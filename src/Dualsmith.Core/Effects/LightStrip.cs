// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Settings;

namespace Dualsmith.Core.Effects;

/// <summary>Preview of a lighting effect. Time runs from left to right.</summary>
/// <param name="current">Returns the settings for colours and speed.</param>
public sealed class LightStrip(LightingSettings current, LightMode mode) : EffectPicture
{
    public override bool Moves => LightEffects.UsesSpeed(mode) || IsMusic || LightEffects.UsesScreen(mode);

    private bool IsMusic => mode is LightMode.MusicBeat or LightMode.MusicTone or LightMode.MusicLevel;

    private double _phase;

    public override void Draw(double passed)
    {
        // Speed in picture widths per second. Music uses its own time in seconds.
        if (Moves)
        {
            _phase += passed * (IsMusic ? 1
                : LightEffects.UsesScreen(mode) ? 0.12
                : 0.06 * Math.Clamp(current.Speed, 0.1, 4));
        }

        var one = (current.Color.R, current.Color.G, current.Color.B);
        var two = (current.Color2.R, current.Color2.G, current.Color2.B);

        if (IsMusic)
        {
            Bars(one, two);
            return;
        }

        if (mode is LightMode.Stick or LightMode.Screen)
        {
            for (var y = 0; y < Height; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    Set(x, y, mode == LightMode.Stick ? Stick(one, x, y) : Screen(x, y));
                }
            }

            return;
        }

        for (var x = 0; x < Width; x++)
        {
            Set(x, 0, At((double)x / Width, one, two));
        }

        RepeatFirstRow();
    }

    private (byte R, byte G, byte B) At(double x, (byte, byte, byte) one, (byte, byte, byte) two)
    {
        var u = (x + _phase) % 1;

        double Wave(int times) => 0.5 - 0.5 * Math.Cos(2 * Math.PI * u * times);

        // Whole number of waves, so that the picture tiles.
        double Noise(double seed) =>
            0.5
                + 0.25 * Math.Sin(2 * Math.PI * 4 * u + seed)
                + 0.15 * Math.Sin(2 * Math.PI * 9 * u + seed * 2.3)
                + 0.1 * Math.Sin(2 * Math.PI * 16 * u + seed * 5);

        // Distance behind and to a point in time, with wrap-around.
        double Since(double moment) => (u - moment + 1) % 1;

        double Near(double moment, double width) =>
            Math.Exp(-Math.Pow(Math.Min(Since(moment), 1 - Since(moment)) / width, 2));

        (byte, byte, byte) Lit(double k) => LightEffects.Mix(Dark, one, Math.Clamp(k, 0, 1));

        switch (mode)
        {
            case LightMode.Breathing: return Lit(Wave(3));
            // Two double beats.
            case LightMode.Heartbeat:
                return Lit(Near(0.12, 0.028) + 0.7 * Near(0.24, 0.028) + Near(0.62, 0.028) + 0.7 * Near(0.74, 0.028));
            case LightMode.TwoColors: return LightEffects.Mix(one, two, Wave(2));
            case LightMode.Rainbow: return LightEffects.Hsv(u);
            case LightMode.Fire:
                return Scale([(120, 10, 0), (235, 50, 0), (255, 140, 10), (255, 215, 80)], Noise(1) * 1.25 - 0.15);
            case LightMode.Ocean: return Scale([(0, 40, 120), (0, 110, 200), (30, 200, 220)], Noise(4));
            case LightMode.Aurora:
                return Scale([(20, 60, 120), (20, 220, 140), (60, 230, 190), (140, 70, 230)], Wave(2));
            case LightMode.Storm:
                return LightEffects.Mix(
                    (20, 28, 90),
                    (235, 240, 255),
                    Math.Min(1, Near(0.27, 0.012) + 0.8 * Near(0.32, 0.02) + Near(0.76, 0.016)));
            case LightMode.Police:
                return (int)(u * 6) % 2 == 0 ? ((byte)255, (byte)25, (byte)35) : ((byte)20, (byte)60, (byte)255);
            // Three presses that fade out.
            case LightMode.Buttons:
            {
                double Press(double moment) => Math.Exp(-Since(moment) / 0.07);

                return LightEffects.Mix(one, two, Math.Min(1, Press(0.08) + Press(0.42) + Press(0.7)));
            }

            case LightMode.Triggers: return LightEffects.Mix(one, two, x);
            case LightMode.Tilt: return LightEffects.Hsv(0.25 + 0.7 * x);
            case LightMode.BatteryLevel: return LightEffects.BatteryColor((int)(x * 100));
            case LightMode.Off: return Dark;
            default: return one;
        }
    }

    // The stick field: the selected colour in the centre and all hues around it.
    private static (byte R, byte G, byte B) Stick((byte, byte, byte) center, int px, int py)
    {
        // The picture is wide, the glow is an ellipse.
        double x = ((double)px / Width - 0.5) * 3.2, y = (double)py / Height - 0.5;
        var hue = (Math.Atan2(y, x) / (2 * Math.PI) + 1) % 1;
        return LightEffects.Mix(
            center, LightEffects.Hsv(hue), Math.Clamp((Math.Sqrt(x * x + y * y) - 0.1) / 0.5, 0, 1));
    }

    // A screen with an ambient glow on the wall behind it.
    private (byte R, byte G, byte B) Screen(int px, int py)
    {
        const double halfWidth = 52, halfHeight = 25;
        double x = px - Width / 2.0, y = py - Height / 2.0;
        var dx = Math.Max(0, Math.Abs(x) - halfWidth);
        var dy = Math.Max(0, Math.Abs(y) - halfHeight);
        // Distance from the edge of the screen.
        var away = Math.Sqrt(dx * dx + dy * dy);
        var at = Math.Clamp(x / halfWidth, -1, 1);
        var color = LightEffects.Hsv((0.62 + 0.13 * at + _phase) % 1);

        // The screen, slightly brighter at the top.
        if (away == 0) return LightEffects.Mix(color, (255, 255, 255), 0.18 * (1 - y / halfHeight));

        const double frame = 4;
        return away < frame
            ? ((byte)8, (byte)9, (byte)14)
            : LightEffects.Mix(Dark, color, 0.85 * Math.Exp(-(away - frame) / 34));
    }

    // Animated bars, either as a level meter or as a waveform around the middle. The periods of the sines have no
    // common multiple, so the pattern does not visibly repeat.
    private void Bars((byte, byte, byte) one, (byte, byte, byte) two)
    {
        for (var i = 0; i < Width * Height; i++)
        {
            Set(i % Width, i / Width, Dark);
        }

        var meter = mode == LightMode.MusicLevel;
        var count = meter ? 16 : 32;
        var step = Width / count;

        for (var i = 0; i < count; i++)
        {
            var x = (double)i / count;
            if (meter)
            {
                var level =
                    0.2 + 0.75 * Math.Abs(Math.Sin(i * 1.7 + 0.6 + _phase * 1.3) * Math.Cos(i * 0.45 + _phase * 0.7));
                for (var cell = 0; cell < 8 && cell < level * 8; cell++)
                {
                    Fill(
                        i * step + 3,
                        Height - 7 - cell * 9,
                        step - 6,
                        6,
                        Scale([(40, 210, 90), (250, 210, 30), (245, 50, 40)], cell / 7.0));
                }

                continue;
            }

            var loud = 0.12 + 0.8 * Math.Abs(Math.Sin(i * 0.9 + _phase * 1.5)) * (0.4 + 0.6 * Math.Pow(
                Math.Cos(x * 4 * Math.PI + _phase), 2));
            var half = Math.Max(2, (int)(loud * Height * 0.42));
            Fill(
                i * step + 3,
                Height / 2 - half,
                step - 6,
                half * 2,
                mode == LightMode.MusicTone ? LightEffects.Hsv(0.85 * x) : LightEffects.Mix(one, two, loud));
        }
    }

    private void Fill(int left, int top, int width, int height, (byte, byte, byte) color)
    {
        for (var y = Math.Max(0, top); y < Math.Min(Height, top + height); y++)
        {
            for (var x = left; x < left + width; x++)
            {
                Set(x, y, color);
            }
        }
    }

    // Interpolates between the colours, 0 = first, 1 = last.
    private static (byte R, byte G, byte B) Scale(ReadOnlySpan<(byte, byte, byte)> colors, double k)
    {
        var at = Math.Clamp(k, 0, 1) * (colors.Length - 1);
        var i = Math.Min((int)at, colors.Length - 2);
        return LightEffects.Mix(colors[i], colors[i + 1], at - i);
    }
}
