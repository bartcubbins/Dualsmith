// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Dualsmith.Controls.Pad3D;
using Dualsmith.Core;
using Dualsmith.Pad3D;
using SkiaSharp;
using Uno.WinUI.Graphics2DSK;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>
/// Lightbar glow behind the window or the tray popup. The glow of one side is rendered once per size and drawn twice,
/// so that only position and colour change per frame. Optionally shows <see cref="Waves"/> and seasonal
/// <see cref="Snow"/>.
/// </summary>
public sealed partial class PageLight : SKCanvasElement
{
    // Far enough to the left to have no effect.
    private const float NoMenu = -1000;
    // Points.
    private const float StepWidth = 14, Fade = 60;

    private static readonly SKPath Star = CreateStar();

    // Visual state of a frame. Nothing is redrawn while it stays the same.
    private readonly record struct Look(
        SKPoint Left, SKPoint Right, SKColor Beam, SKColor Lines, float Strength, bool Snows, float Menu);

    private SKImage? _beam;
    // Bounds of the glow, with the slot at 0.
    private SKRect _size;
    private (Vector2 Picture, float Scale) _place;
    private Look _look;

    /// <summary>
    /// Used behind the whole window: waves are weaker behind the menu and stop while the window is inactive. The popup
    /// closes instead.
    /// </summary>
    public bool IsOfWindow { get; set; }

    /// <summary>Limits the waves to the upper part. NaN = full height.</summary>
    public double WavesHeight { get; set; } = double.NaN;

    public PageLight() => IsHitTestVisible = false;

    /// <param name="picture">Element that shows the controller. Its parent must not be animated.</param>
    /// <param name="light">Lightbar colour, 0..1 per channel.</param>
    internal void Show(PadRenderer renderer, FrameworkElement picture, PadPose pose, Vector3 light)
    {
        if (VisualTreeHelper.GetParent(picture) is not UIElement parent) return;

        var place = (new Vector2((float)picture.ActualWidth, (float)picture.ActualHeight),
            (float)(XamlRoot?.RasterizationScale ?? 1));
        if (_beam == null || place != _place)
        {
            const int min = 16;
            if (Math.Min(place.Item1.X, place.Item1.Y) < min) return;

            _place = place;
            _size = LightShape.GetSize(place.Item1.X, place.Item1.Y, pose.Distance);
            _beam?.Dispose();
            _beam = LightShape.Draw(_size, place.Item2);
            Invalidate();
        }

        var at = parent
            .TransformToVisual(this)
            .TransformPoint(new Point(picture.ActualOffset.X, picture.ActualOffset.Y));

        // The light moves with the controller.
        var (left, right) = pose.LightFrom(place.Item1.X / place.Item1.Y);
        // A dim light is the same colour with less opacity, because dark colours look dirty.
        var lamp = Vector3.Clamp(light, Vector3.Zero, Vector3.One);
        var max = MathF.Max(lamp.X, MathF.Max(lamp.Y, lamp.Z));
        ChangeTo(_look with
        {
            Left = On(left),
            Right = On(right),
            Beam = max <= 0 ? default : GetColor(lamp / max, max),
            Menu = IsOfWindow ? (float)at.X : NoMenu
        });

        // Round to whole pixels, otherwise every tiny movement would redraw the page.
        SKPoint On(Vector2 slot)
        {
            var (size, scale) = place;
            var point = new Vector2((float)at.X, (float)at.Y) + new Vector2(1 + slot.X, 1 - slot.Y) / 2 * size;
            var whole = Vector2.Round(point * scale) / scale;
            return new SKPoint(whole.X, whole.Y);
        }
    }

    /// <summary>Draws waves and snow. Call after <see cref="Show"/>.</summary>
    /// <param name="strength">Strength of the waves, 0..1. Snow is only shown at full strength.</param>
    /// <param name="now">Current time in seconds.</param>
    internal void ShowWaves(PadRenderer renderer, Vector3 light, float strength, double now)
    {
        var isDark = ActualTheme == ElementTheme.Dark;
        ChangeTo(_look with
        {
            Lines = GetColor(Waves.GetColor(light, isDark), 1),
            Strength = strength,
            // Without animations there is no snow, as static flakes would look odd.
            Snows = IsOfWindow && strength >= 1 && Floating.IsAllowed && Snow.IsSnowing(AppServices.Settings.Settings)
        });

        var isSeen = !IsOfWindow || App.Window is { IsInFront: true };
        if (Floating.IsAllowed && isSeen && Waves.Step(now))
        {
            Invalidate();
        }
    }

    public void Hide()
    {
        if (_beam == null) return;

        _beam.Dispose();
        _beam = null;
        _look = default;
        Invalidate();
    }

    private void ChangeTo(Look look)
    {
        if (look == _look) return;

        _look = look;
        Invalidate();
    }

    private static SKColor GetColor(Vector3 color, float strength)
    {
        return new SKColor(Part(color.X), Part(color.Y), Part(color.Z), Part(strength));

        static byte Part(float v) => (byte)MathF.Round(Math.Clamp(v, 0, 1) * 255);
    }

    protected override void RenderOverride(SKCanvas canvas, Size area)
    {
        if (_beam is not { } beam) return;

        if (_look.Beam.Alpha > 0)
        {
            using var paint = new SKPaint { Color = _look.Beam };
            foreach (var slot in (ReadOnlySpan<SKPoint>)[_look.Left, _look.Right])
            {
                var place = _size;
                place.Offset(slot);
                canvas.DrawImage(beam, place, new SKSamplingOptions(SKFilterMode.Linear), paint);
            }
        }

        if (_look.Strength > 0)
        {
            DrawLines(canvas, (float)area.Width, (float)(double.IsNaN(WavesHeight) ? area.Height : WavesHeight));
        }

        if (_look.Snows)
        {
            DrawSnow(canvas, (float)area.Width, (float)area.Height);
        }
    }

    // Drawn as thin triangle strips instead of paths. Skia cannot draw such long smooth paths on the GPU: it rasterises
    // each line on the CPU in every frame, at the size of the page. That was more than half of the cost of the home
    // page.
    private void DrawLines(SKCanvas canvas, float width, float height)
    {
        // Vertices per column: transparent edge, two opaque ones, transparent edge.
        const int across = 4;
        var columns = (int)MathF.Ceiling(width / StepWidth) + 2;
        var points = new SKPoint[Waves.Lines * columns * across];
        var colors = new SKColor[points.Length];
        var corners = new ushort[Waves.Lines * (columns - 1) * (across - 1) * 6];
        var (point, corner) = (0, 0);

        // Fade over one pixel at both edges for antialiasing.
        var soft = 0.5f / _place.Scale;
        ReadOnlySpan<float> edges =
        [
            -Waves.LineWidth / 2 - soft, -Waves.LineWidth / 2 + soft, Waves.LineWidth / 2 - soft,
            Waves.LineWidth / 2 + soft
        ];

        for (var i = 0; i < Waves.Lines; i++)
        {
            var line = i / (Waves.Lines - 1f) - 0.5f;
            var strength = 255 * Waves.GetStrength(line) * _look.Strength;
            for (var column = 0; column < columns; column++)
            {
                var x = (column - 1) * StepWidth;
                var y = height * Waves.HeightAt(x, width, line);
                var rise = height * (Waves.HeightAt(x + 1, width, line) - Waves.HeightAt(x - 1, width, line)) / 2;
                var aside = Vector2.Normalize(new Vector2(-rise, 1));

                // Fainter behind the menu.
                var free = Math.Clamp((x - _look.Menu + Fade) / (2 * Fade), 0, 1);
                var full = _look.Lines.WithAlpha((byte)(strength * float.Lerp(Waves.BehindMenu, 1, free)));

                for (var edge = 0; edge < across; edge++)
                {
                    if (column > 0 && edge > 0)
                    {
                        // Two triangles between this column and the previous one.
                        var (a, b) = ((ushort)(point - 1), (ushort)point);
                        var (c, d) = ((ushort)(a - across), (ushort)(b - across));
                        foreach (var number in (ReadOnlySpan<ushort>)[a, b, c, c, b, d])
                        {
                            corners[corner++] = number;
                        }
                    }

                    points[point] = new SKPoint(x + aside.X * edges[edge], y + aside.Y * edges[edge]);
                    colors[point++] = edge is 0 or across - 1 ? full.WithAlpha(0) : full;
                }
            }
        }

        using var strips = SKVertices.CreateCopy(SKVertexMode.Triangles, points, null, colors, corners);
        using var paint = new SKPaint();
        // Use only the vertex colours.
        canvas.DrawVertices(strips, SKBlendMode.Dst, paint);
    }

    private void DrawSnow(SKCanvas canvas, float width, float height)
    {
        var white = GetColor(Snow.GetColor(ActualTheme == ElementTheme.Dark), 1);
        // With soft edges.
        using var dot = SKShader.CreateRadialGradient(
            default, 1, [white, white, white.WithAlpha(0)], [0, 0.35f, 1], SKShaderTileMode.Clamp);
        using var dots = new SKPaint { Shader = dot, IsAntialias = true };
        using var stars = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = Snow.ArmWidth,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };

        var count = Snow.CountFor(width, height);
        for (var i = 0; i < count; i++)
        {
            var flake = Snow.GetFlake(i, width, height, Waves.Time);
            var near = Math.Clamp((flake.At.X - _look.Menu + Fade) / (2 * Fade), 0, 1);
            var strength = (byte)(255 * flake.Strength * (Waves.BehindMenu + (1 - Waves.BehindMenu) * near));

            using var place = new SKAutoCanvasRestore(canvas);
            canvas.Translate(flake.At.X, flake.At.Y);
            canvas.Scale(flake.Radius);

            if (flake.IsStar)
            {
                canvas.RotateRadians(flake.Turn);
                stars.Color = white.WithAlpha(strength);
                canvas.DrawPath(Star, stars);
            }
            else
            {
                // Alpha only, the colour comes from the shader.
                dots.Color = SKColors.White.WithAlpha(strength);
                canvas.DrawCircle(default, 1, dots);
            }
        }
    }

    // A snowflake with a radius of 1: six arms with two pairs of branches each.
    private static SKPath CreateStar()
    {
        using var star = new SKPathBuilder();
        for (var i = 0; i < 6; i++)
        {
            var arm = i * MathF.PI / 3;
            Line(default, On(arm, 1));

            foreach (var (from, length) in Snow.Branches)
            {
                Line(On(arm, from), On(arm, from) + On(arm + MathF.PI / 3, length));
                Line(On(arm, from), On(arm, from) + On(arm - MathF.PI / 3, length));
            }
        }

        return star.Detach();

        static SKPoint On(float angle, float far) => new(far * MathF.Cos(angle), far * MathF.Sin(angle));

        void Line(SKPoint from, SKPoint to)
        {
            star.MoveTo(from);
            star.LineTo(to);
        }
    }
}
