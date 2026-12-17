// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Numerics;
using Android.Graphics;
using Android.Views;
using Dualsmith.Core;
using Dualsmith.Core.DualSense;
using Buttons = Dualsmith.Core.DualSense.Buttons;
using Path = Android.Graphics.Path;

namespace Dualsmith.Droid;

/// <summary>Horizontal bar, 0..1.</summary>
internal sealed class LevelBar() : View(Ui.Context)
{
    private readonly Paint _paint = new(PaintFlags.AntiAlias);
    private readonly Color _back = Ui.Inset, _accent = Ui.Accent;
    private double _value;

    public double Value
    {
        set
        {
            if (_value == value) return;

            _value = value;
            Invalidate();
        }
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec) =>
        SetMeasuredDimension(MeasureSpec.GetSize(widthMeasureSpec), Ui.Dp(12));

    protected override void OnDraw(Canvas canvas)
    {
        float h = Height, r = h / 2;
        _paint.Color = _back;
        canvas.DrawRoundRect(0, 0, Width, h, r, r, _paint);
        if (_value <= 0) return;

        _paint.Color = _accent;
        canvas.DrawRoundRect(0, 0, Math.Max(h, (float)(Width * _value)), h, r, r, _paint);
    }
}

/// <summary>Shows how far a trigger is pressed, with a line at the maximum so far.</summary>
internal sealed class PressColumn() : View(Ui.Context)
{
    private readonly Paint _paint = new(PaintFlags.AntiAlias) { TextAlign = Paint.Align.Center };
    private readonly Color _back = Ui.Inset, _accent = Ui.Accent, _text = Ui.OnSurface;
    private readonly Typeface? _font = Ui.MonoFont;
    private double _now, _deepest;

    /// <param name="now">0..1</param>
    /// <param name="deepest">Maximum so far, 0..1, 0 = no line.</param>
    public void Update(double now, double deepest)
    {
        if ((now, deepest) == (_now, _deepest)) return;

        (_now, _deepest) = (now, deepest);
        Invalidate();
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec) =>
        SetMeasuredDimension(MeasureSpec.GetSize(widthMeasureSpec), Ui.Dp(200));

    protected override void OnDraw(Canvas canvas)
    {
        float middle = Width / 2f, half = Ui.Dp(38), high = Height - Ui.Dp(34), round = Ui.Dp(14);
        _paint.Color = _back;
        canvas.DrawRoundRect(middle - half, 0, middle + half, high, round, round, _paint);

        _paint.Color = _accent;
        if (_now > 0)
        {
            var fill = (float)Math.Clamp(_now, 0, 1) * high;
            var r = Math.Min(round, fill / 2);
            canvas.DrawRoundRect(middle - half, high - fill, middle + half, high, r, r, _paint);
        }

        if (_deepest > 0)
        {
            var y = high - (float)Math.Clamp(_deepest, 0, 1) * high;
            canvas.DrawRect(middle - half - Ui.Dp(8), y, middle + half + Ui.Dp(8), y + Ui.Dp(3), _paint);
        }

        _paint.Color = _text;
        _paint.TextSize = Ui.Dp(20);
        _paint.SetTypeface(_font);
        canvas.DrawText(Ui.Percent(_now), middle, Height - Ui.Dp(6), _paint);
    }
}

/// <summary>Slider whose track shows the available colours.</summary>
internal sealed class ColorBar : View
{
    private readonly Paint
        _track = new(PaintFlags.AntiAlias),
        _thumb = new(PaintFlags.AntiAlias),
        _ring = new(PaintFlags.AntiAlias);

    private readonly Action<float> _changed;
    private int[] _colors = [];
    private float _value;

    public ColorBar(string name, Action<float> changed) : base(Ui.Context)
    {
        _changed = changed;
        ContentDescription = Loc.T(name);
        _ring.SetStyle(Paint.Style.Stroke);
        _ring.StrokeWidth = Ui.Dp(3);
        _ring.Color = Color.White;
        _ring.SetShadowLayer(Ui.Dp(2), 0, Ui.Dp(1), Ui.Faded(Color.Black, 110));
    }

    public void Set(int[] colors, float value, int thumb)
    {
        _colors = colors;
        _value = Math.Clamp(value, 0, 1);
        _thumb.Color = new Color(thumb);
        Shade();
        Invalidate();
    }

    private float Edge => Height / 2f;

    private void Shade()
    {
        if (Width > 0 && _colors.Length > 1)
        {
            _track.SetShader(new LinearGradient(Edge, 0, Width - Edge, 0, _colors, null, Shader.TileMode.Clamp!));
        }
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh) => Shade();

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec) =>
        SetMeasuredDimension(MeasureSpec.GetSize(widthMeasureSpec), Ui.Dp(36));

    protected override void OnDraw(Canvas canvas)
    {
        float h = Height, half = Ui.Dp(9), r = h / 2 - Ui.Dp(4), x = Edge + _value * (Width - h);
        canvas.DrawRoundRect(Edge - half, h / 2 - half, Width - Edge + half, h / 2 + half, half, half, _track);
        canvas.DrawCircle(x, h / 2, r, _thumb);
        canvas.DrawCircle(x, h / 2, r, _ring);
    }

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e == null) return false;

        Parent?.RequestDisallowInterceptTouchEvent(true);
        _changed(Math.Clamp((e.GetX() - Edge) / Math.Max(Width - Height, 1), 0, 1));
        return true;
    }
}

/// <summary>Touchpad with the current touches and their trails. Highlighted while pressed.</summary>
internal sealed class TouchpadPlot() : View(Ui.Context)
{
    private const double TrailSeconds = 0.6;

    private readonly Paint
        _paint = new(PaintFlags.AntiAlias),
        _line = new(PaintFlags.AntiAlias) { StrokeCap = Paint.Cap.Round, StrokeJoin = Paint.Join.Round };

    private readonly Color _accent = Ui.Accent, _muted = Ui.Muted, _back = Ui.Raised;
    private readonly Queue<(Vector2 At, long Time)>[] _paths = [new(), new()];
    private readonly byte[] _ids = new byte[2];
    private readonly Path _path = new();
    private InputState? _s;

    public void Update(InputState s)
    {
        if (ReferenceEquals(s, _s) && _paths.All(p => p.Count == 0)) return;

        _s = s;
        for (var i = 0; i < 2; i++)
        {
            var touch = i == 0 ? s.Touch0 : s.Touch1;
            var path = _paths[i];

            if (touch.Active)
            {
                if (touch.Id != _ids[i])
                {
                    // A new touch, not a jump of the current one.
                    path.Clear();
                }

                _ids[i] = touch.Id;
                path.Enqueue((new Vector2(
                    touch.X / (float)InputState.TouchpadWidth,
                    touch.Y / (float)InputState.TouchpadHeight), Stopwatch.GetTimestamp()));
            }

            while (path.TryPeek(out var oldest) && Stopwatch.GetElapsedTime(oldest.Time).TotalSeconds > TrailSeconds)
            {
                path.Dequeue();
            }
        }

        Invalidate();
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        var width = MeasureSpec.GetSize(widthMeasureSpec);
        SetMeasuredDimension(width, width * InputState.TouchpadHeight / InputState.TouchpadWidth);
    }

    protected override void OnDraw(Canvas canvas)
    {
        float w = Width, h = Height, r = Ui.Dp(28);
        _paint.Color = _back;
        canvas.DrawRoundRect(0, 0, w, h, r, r, _paint);
        if (_s is not { } s) return;

        if (s.IsPressed(Buttons.Touchpad))
        {
            _paint.Color = Ui.Faded(_accent, 70);
            canvas.DrawRoundRect(0, 0, w, h, r, r, _paint);
        }

        _line.SetStyle(Paint.Style.Stroke);
        _line.StrokeWidth = Ui.Dp(4);

        for (var i = 1; i >= 0; i--)
        {
            var color = i == 0 ? _accent : _muted;
            _path.Reset();
            var first = true;

            foreach (var (at, _) in _paths[i])
            {
                if (first)
                {
                    _path.MoveTo(at.X * w, at.Y * h);
                }
                else
                {
                    _path.LineTo(at.X * w, at.Y * h);
                }

                first = false;
            }

            _line.Color = Ui.Faded(color, 110);
            canvas.DrawPath(_path, _line);
            var touch = i == 0 ? s.Touch0 : s.Touch1;
            if (!touch.Active) continue;

            _paint.Color = color;
            canvas.DrawCircle(
                touch.X * w / InputState.TouchpadWidth, touch.Y * h / InputState.TouchpadHeight, Ui.Dp(12), _paint);
        }
    }
}

