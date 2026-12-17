// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Android.Graphics;
using Android.Views;
using Dualsmith.Core;
using Path = Android.Graphics.Path;

namespace Dualsmith.Droid;

/// <summary>Line chart over time. Touching it shows the nearest value.</summary>
internal abstract class LineChart : View
{
    private readonly int _height;
    private readonly Paint _fill = new(PaintFlags.AntiAlias), _text = new(PaintFlags.AntiAlias);

    private readonly Paint _line = new(PaintFlags.AntiAlias)
    {
        StrokeCap = Paint.Cap.Round,
        StrokeJoin = Paint.Join.Round,
    };

    private readonly Color _accent = Ui.Accent, _muted = Ui.Muted;
    private readonly Path _path = new();
    private readonly DashPathEffect _dashes = new([Ui.Dp(4), Ui.Dp(4)], 0);
    private float? _finger;

    /// <param name="height">In dp.</param>
    protected LineChart(double height) : base(Ui.Context)
    {
        _height = Ui.Dp(height);
        _line.SetStyle(Paint.Style.Stroke);
        _text.SetTypeface(Ui.Font);
        _text.Color = _muted;
        _text.TextSize = Android.Util.TypedValue.ApplyDimension(
            Android.Util.ComplexUnitType.Sp, 11, Ui.Context.Resources!.DisplayMetrics);
    }

    protected abstract int Count { get; }

    /// <summary>Maximum of the scale.</summary>
    protected abstract double ScaleEnd { get; }

    protected abstract Vector2 At(int index);

    /// <summary>Tooltip text.</summary>
    protected abstract string GetText(int index);

    /// <summary>Draws the data using the methods below. Not called without data.</summary>
    protected abstract void DrawChart(Canvas canvas);

    protected float From => Ui.Dp(38);
    protected float To => Width - Ui.Dp(10);
    // Leaves room for the tooltip.
    private float Highest => Ui.Dp(24);
    private float Lowest => Height - Ui.Dp(24);

    protected float AtY(double value) => Lowest - (float)Math.Clamp(value / ScaleEnd, 0, 1) * (Lowest - Highest);

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec) =>
        SetMeasuredDimension(MeasureSpec.GetSize(widthMeasureSpec), _height);

    protected override void OnDraw(Canvas canvas)
    {
        if (Count == 0) return;

        DrawChart(canvas);
        if (_finger is not { } finger) return;

        var nearest = Enumerable.Range(0, Count).MinBy(i => Math.Abs(At(i).X - finger));
        var x = At(nearest).X;
        _line.StrokeWidth = Ui.Dp(1);
        _line.Color = Ui.Faded(_muted, 180);
        canvas.DrawLine(x, Highest, x, Lowest, _line);

        var text = GetText(nearest);
        var width = _text.MeasureText(text);
        canvas.DrawText(text, Math.Clamp(x - width / 2, From, Math.Max(From, To - width)), Ui.Dp(14), _text);
        DrawDot(canvas, nearest);
    }

    /// <param name="unit">Unit shown after the numbers.</param>
    protected void DrawScale(Canvas canvas, int parts, string unit = "")
    {
        _line.StrokeWidth = Ui.Dp(1);
        for (var i = 0; i <= parts; i++)
        {
            var value = ScaleEnd * i / parts;
            var y = AtY(value);
            _line.Color = Ui.Faded(_muted, i == 0 ? 115 : 38);
            canvas.DrawLine(From, y, To, y, _line);
            canvas.DrawText($"{value:0.#}{unit}", 0, y + _text.TextSize / 3, _text);
        }
    }

    /// <summary>Draws a labelled dashed line.</summary>
    protected void DrawLimit(Canvas canvas, double value, string name)
    {
        var y = AtY(value);
        _line.StrokeWidth = Ui.Dp(1);
        _line.Color = Ui.Faded(_muted, 180);
        _line.SetPathEffect(_dashes);
        canvas.DrawLine(From, y, To, y, _line);
        _line.SetPathEffect(null);
        canvas.DrawText(Loc.T(name), From + Ui.Dp(6), y - Ui.Dp(4), _text);
    }

    protected void DrawLine(Canvas canvas)
    {
        _path.Reset();
        for (var i = 0; i < Count; i++)
        {
            var at = At(i);
            if (i == 0)
            {
                _path.MoveTo(at.X, at.Y);
            }
            else
            {
                _path.LineTo(at.X, at.Y);
            }
        }

        _line.StrokeWidth = Ui.Dp(2.5);
        _line.Color = _accent;
        canvas.DrawPath(_path, _line);
    }

    protected void DrawDot(Canvas canvas, int index) => DrawDot(canvas, index, 5, _accent);

    /// <param name="radius">In dp.</param>
    protected void DrawDot(Canvas canvas, int index, double radius, Color color)
    {
        var at = At(index);
        _fill.Color = color;
        canvas.DrawCircle(at.X, at.Y, Ui.Dp(radius), _fill);
        _line.StrokeWidth = Ui.Dp(radius > 4 ? 2 : 1);
        _line.Color = Color.White;
        canvas.DrawCircle(at.X, at.Y, Ui.Dp(radius), _line);
    }

    /// <summary>Draws a label below the axis.</summary>
    /// <param name="side">Horizontal alignment: 0 = x is the left edge of the text, 1 = the right edge.</param>
    protected void DrawTime(Canvas canvas, string text, float x, float side) =>
        canvas.DrawText(text, x - _text.MeasureText(text) * side, Height - Ui.Dp(6), _text);

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null) return false;

        Parent?.RequestDisallowInterceptTouchEvent(true);
        _finger = e.ActionMasked is MotionEventActions.Up or MotionEventActions.Cancel ? null : e.GetX();
        Invalidate();

        return true;
    }
}
