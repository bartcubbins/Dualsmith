// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Animation;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;

namespace Dualsmith.Droid;

/// <summary>
/// Glyph from the icon font shared with the Windows app, for icons that change: battery and connection quality.
/// </summary>
internal sealed class IconSign : Drawable
{
    private const double GlowSeconds = 2.4;
    private const int Pale = 64, FrameMs = 50;

    private readonly Paint _paint = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center };
    private readonly Color _color;
    private readonly int _size;
    private readonly Java.Lang.Runnable _next;

    /// <param name="size">In dp.</param>
    public IconSign(Color color, double size)
    {
        (_color, _size) = (color, Ui.Dp(size));
        _paint.SetTypeface(Ui.IconFont);
        _next = new(InvalidateSelf);
    }

    public string Sign
    {
        get;
        set
        {
            if (field == value) return;

            field = value;
            InvalidateSelf();
        }
    } = "";

    /// <summary>Glowing overlay, empty for none.</summary>
    public string Glowing
    {
        get;
        set
        {
            if (field == value) return;

            field = value;
            InvalidateSelf();
        }
    } = "";

    public override int IntrinsicWidth => _size;
    public override int IntrinsicHeight => _size;
    public override int Opacity => (int)Format.Translucent;

    public override void SetAlpha(int alpha) { }

    public override void SetColorFilter(ColorFilter? colorFilter) => _paint.SetColorFilter(colorFilter);

    public override void Draw(Canvas canvas)
    {
        _paint.TextSize = Bounds.Height();
        Draw(canvas, Sign, 255);
        if (Glowing == "") return;

        if (!ValueAnimator.AreAnimatorsEnabled())
        {
            Draw(canvas, Glowing, 255);
            return;
        }

        var now = SystemClock.UptimeMillis();
        var glow = 0.5 + 0.5 * Math.Cos(now / 1000.0 % GlowSeconds / GlowSeconds * 2 * Math.PI);
        Draw(canvas, Glowing, Pale + (int)((255 - Pale) * glow));
        ScheduleSelf(_next, now + FrameMs);
    }

    private void Draw(Canvas canvas, string sign, int alpha)
    {
        _paint.Color = Ui.Faded(_color, alpha);
        var middle = Bounds.ExactCenterY() - (_paint.Ascent() + _paint.Descent()) / 2;
        canvas.DrawText(sign, Bounds.ExactCenterX(), middle, _paint);
    }
}
