// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using System.Numerics;
using Android.Graphics;
using Android.Views;
using Dualsmith.Core.Calibration;
using Path = Android.Graphics.Path;

namespace Dualsmith.Droid;

/// <summary>
/// Stick position with a short trail, the dead zone and the raw position. The measured edge is drawn as a curve, with
/// marks showing coverage and circularity for each direction.
/// </summary>
internal sealed class StickPlot : View
{
    // Relative to the width, leaving space for the marks around the circle.
    private const double Radius = 0.37, MarkFrom = 0.426, MarkTo = 0.458;
    private const double TrailSeconds = 0.35;
    private const double GoodError = 0.05, FairError = 0.12;

    private readonly Paint _fill = new(PaintFlags.AntiAlias);

    private readonly Paint _line = new(PaintFlags.AntiAlias)
    {
        StrokeCap = Paint.Cap.Round,
        StrokeJoin = Paint.Join.Round,
    };

    private readonly Color _accent = Ui.Accent, _muted = Ui.Muted, _disk = Ui.Inset;
    private readonly Path _edge = new(), _path = new();
    private readonly Queue<(double X, double Y, long Time)> _trail = new();
    private readonly double[] _radius = new double[CircularityMeter.Sectors];
    private (double X, double Y) _at;
    private (double X, double Y)? _raw;
    private double _zone, _sum;

    // The marks by colour. They and the edge are only built again after a change, because this takes many calls.
    private readonly (Path Path, Color Color, int Alpha)
        _notSeen = (new(), Ui.Muted, 60),
        _good = (new(), Ui.Good, 255),
        _fair = (new(), Ui.Fair, 255),
        _bad = (new(), Ui.Bad, 255);
    private bool _isOutlineOld = true, _isClosed;

    /// <summary>Precise mode for dead zone and centre: smaller dot, filled zone.</summary>
    public bool IsPrecise { get; set; }

    public StickPlot() : base(Ui.Context) => _line.SetStyle(Paint.Style.Stroke);

    /// <param name="raw">Position without calibration, null to hide it.</param>
    /// <param name="zone">Radius of the dead zone, 0..1.</param>
    /// <param name="gate">Measured edge.</param>
    public void Update(
        (double x, double y) at, (double x, double y)? raw = null, double zone = 0, CircularityMeter? gate = null)
    {
        var now = Stopwatch.GetTimestamp();
        var moved = at != _at || raw != _raw || zone != _zone;
        (_at, _raw, _zone) = (at, raw, zone);

        if (moved)
        {
            _trail.Enqueue((at.x, at.y, now));
        }

        while (_trail.TryPeek(out var oldest)
            && Stopwatch.GetElapsedTime(oldest.Time, now).TotalSeconds > TrailSeconds)
        {
            _trail.Dequeue();
            moved = true;
        }

        var sum = gate?.MaxRadius.Sum() ?? 0;
        if (sum != _sum)
        {
            _sum = sum;
            Array.Clear(_radius);
            gate?.MaxRadius.CopyTo(_radius, 0);
            _isOutlineOld = true;
            moved = true;
        }

        if (moved)
        {
            Invalidate();
        }
    }

    protected override void OnMeasure(int widthMeasureSpec, int heightMeasureSpec)
    {
        var width = MeasureSpec.GetSize(widthMeasureSpec);
        SetMeasuredDimension(width, Math.Min(width, Ui.Dp(220)));
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh) => _isOutlineOld = true;

    private float Middle => Width / 2f;
    private float Size => Math.Min(Width, Height);

    // Not a PointF, which is a Java object: hundreds of them per frame make the garbage collector stop the app.
    private Vector2 On(double x, double y) =>
        new(Middle + (float)(x * Radius) * Size, Height / 2f + (float)(y * Radius) * Size);

    private static (double X, double Y) Direction(int sector)
    {
        var (sin, cos) = Math.SinCos(sector * 2 * Math.PI / CircularityMeter.Sectors - Math.PI);
        return (cos, sin);
    }

    protected override void OnDraw(Canvas canvas)
    {
        var (x, y, r) = (Middle, Height / 2f, (float)Radius * Size);
        _fill.Color = _disk;
        canvas.DrawCircle(x, y, r, _fill);

        Pen(1, _muted, 60);
        canvas.DrawCircle(x, y, r / 2, _line);
        canvas.DrawLine(x - r, y, x + r, y, _line);
        canvas.DrawLine(x, y - r, x, y + r, _line);

        if (_isOutlineOld)
        {
            BuildMarks();
            BuildEdge();
            _isOutlineOld = false;
        }

        DrawMarks(canvas);
        DrawEdge(canvas);
        DrawZone(canvas, x, y, r);
        DrawTrail(canvas);

        if (_raw is { } raw)
        {
            var p = On(raw.X, raw.Y);
            _fill.Color = _muted;
            canvas.DrawCircle(p.X, p.Y, Ui.Dp(4), _fill);
        }

        var dot = On(_at.X, _at.Y);
        var size = Ui.Dp(IsPrecise ? 4.5 : 8);
        _fill.Color = _accent;
        canvas.DrawCircle(dot.X, dot.Y, size, _fill);
        Pen(IsPrecise ? 1.5 : 2.5, Color.White, 255);
        canvas.DrawCircle(dot.X, dot.Y, size, _line);
    }

    private void Pen(double width, Color color, int alpha)
    {
        _line.StrokeWidth = Ui.Dp(width);
        _line.Color = Ui.Faded(color, alpha);
    }

    private void BuildMarks()
    {
        foreach (var (path, _, _) in new[] { _notSeen, _good, _fair, _bad })
        {
            path.Reset();
        }

        for (var i = 0; i < _radius.Length; i++)
        {
            var error = Math.Abs(1 - _radius[i]);
            var (path, _, _) = _radius[i] <= 0 ? _notSeen
                : error < GoodError ? _good
                : error < FairError ? _fair
                : _bad;

            var (dx, dy) = Direction(i);
            var from = On(dx * MarkFrom / Radius, dy * MarkFrom / Radius);
            var to = On(dx * MarkTo / Radius, dy * MarkTo / Radius);
            path.MoveTo(from.X, from.Y);
            path.LineTo(to.X, to.Y);
        }
    }

    private void DrawMarks(Canvas canvas)
    {
        foreach (var (path, color, alpha) in new[] { _notSeen, _good, _fair, _bad })
        {
            Pen(3, color, alpha);
            canvas.DrawPath(path, _line);
        }
    }

    // Each visited arc separately, without connecting them across gaps.
    private void BuildEdge()
    {
        var n = _radius.Length;
        _edge.Reset();
        _isClosed = _radius.All(r => r > 0);

        if (_isClosed)
        {
            AddCurve(0, n);
            return;
        }

        for (var i = 0; i < n; i++)
        {
            if (_radius[i] <= 0 || _radius[(i + n - 1) % n] > 0) continue;

            var length = 1;
            while (_radius[(i + length) % n] > 0)
            {
                length++;
            }

            if (length > 1)
            {
                AddCurve(i, length);
            }
        }
    }

    private void DrawEdge(Canvas canvas)
    {
        if (_isClosed)
        {
            _fill.Color = Ui.Faded(_accent, 30);
            canvas.DrawPath(_edge, _fill);
        }

        Pen(2, _accent, 230);
        canvas.DrawPath(_edge, _line);
    }

    // A smooth curve through the measured points (Catmull-Rom), closed if it contains all points.
    private void AddCurve(int start, int count)
    {
        var n = _radius.Length;
        var closed = count == n;

        Vector2 P(int i)
        {
            var k = (start + (closed ? i : Math.Clamp(i, 0, count - 1)) + n) % n;
            var (dx, dy) = Direction(k);
            return On(dx * _radius[k], dy * _radius[k]);
        }

        var first = P(0);
        _edge.MoveTo(first.X, first.Y);

        for (var i = 0; i < (closed ? count : count - 1); i++)
        {
            var (a, b, c, d) = (P(i - 1), P(i), P(i + 1), P(i + 2));
            _edge.CubicTo(
                b.X + (c.X - a.X) / 6,
                b.Y + (c.Y - a.Y) / 6,
                c.X - (d.X - b.X) / 6,
                c.Y - (d.Y - b.Y) / 6,
                c.X,
                c.Y);
        }

        if (closed)
        {
            _edge.Close();
        }
    }

    private void DrawZone(Canvas canvas, float x, float y, float r)
    {
        if (_zone <= 0) return;

        if (IsPrecise)
        {
            _fill.Color = Ui.Faded(_accent, 40);
            canvas.DrawCircle(x, y, (float)_zone * r, _fill);
        }

        Pen(1.5, _muted, 200);
        canvas.DrawCircle(x, y, (float)_zone * r, _line);
    }

    private void DrawTrail(Canvas canvas)
    {
        if (_trail.Count < 2) return;

        _path.Reset();
        foreach (var (x, y, _) in _trail)
        {
            var p = On(x, y);
            if (_path.IsEmpty)
            {
                _path.MoveTo(p.X, p.Y);
            }
            else
            {
                _path.LineTo(p.X, p.Y);
            }
        }

        Pen(4, _accent, 90);
        canvas.DrawPath(_path, _line);
    }
}
