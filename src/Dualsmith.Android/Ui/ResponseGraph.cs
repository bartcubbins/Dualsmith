// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Android.Graphics;
using Android.Views;
using Path = Android.Graphics.Path;

namespace Dualsmith.Droid;

/// <summary>
/// Response curve: input on the x axis, value received by games on the y axis. The dot marks the current input.
/// </summary>
/// <param name="response">Maps 0..1 to 0..1.</param>
internal sealed class ResponseGraph(Func<double, double> response) : View(Ui.Context)
{
    private const int Steps = 120, Cells = 4;

    private readonly Paint _fill = new(PaintFlags.AntiAlias);

    private readonly Paint _line = new(PaintFlags.AntiAlias)
    {
        StrokeCap = Paint.Cap.Round,
        StrokeJoin = Paint.Join.Round,
    };

    private readonly Color _accent = Ui.Accent, _muted = Ui.Muted, _back = Ui.Inset;
    private readonly Path _path = new();
    private double _at;

    /// <param name="tilt">Current input, 0..1.</param>
    public void Update(double tilt)
    {
        if (tilt == _at) return;

        _at = tilt;
        Invalidate();
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec) =>
        SetMeasuredDimension(MeasureSpec.GetSize(widthMeasureSpec), Ui.Dp(150));

    protected override void OnDraw(Canvas canvas)
    {
        float w = Width, h = Height, edge = Ui.Dp(14), round = Ui.Dp(12);

        float X(double v) => edge + (float)v * (w - 2 * edge);
        float Y(double v) => h - edge - (float)v * (h - 2 * edge);

        _fill.Color = _back;
        canvas.DrawRoundRect(0, 0, w, h, round, round, _fill);
        _line.SetStyle(Paint.Style.Stroke);
        _line.StrokeWidth = Ui.Dp(1);

        for (var i = 0; i <= Cells; i++)
        {
            var at = i / (double)Cells;
            _line.Color = Ui.Faded(_muted, i == 0 ? 130 : 36);
            canvas.DrawLine(X(at), Y(0), X(at), Y(1), _line);
            canvas.DrawLine(X(0), Y(at), X(1), Y(at), _line);
        }

        _path.Reset();
        _path.MoveTo(X(0), Y(response(0)));

        for (var i = 1; i <= Steps; i++)
        {
            var at = i / (double)Steps;
            _path.LineTo(X(at), Y(response(at)));
        }

        _line.StrokeWidth = Ui.Dp(3);
        _line.Color = _accent;
        canvas.DrawPath(_path, _line);

        var (x, y) = (X(_at), Y(response(_at)));
        _fill.Color = _accent;
        canvas.DrawCircle(x, y, Ui.Dp(7), _fill);
        _line.StrokeWidth = Ui.Dp(2.5);
        _line.Color = Color.White;
        canvas.DrawCircle(x, y, Ui.Dp(7), _line);
    }
}
