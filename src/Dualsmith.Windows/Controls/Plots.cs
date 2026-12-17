// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.Calibration;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace Dualsmith.Controls;

/// <summary>
/// Stick position with a short trail, optional raw position and dead zone. The measured edge is drawn as a curve, with
/// marks showing coverage and circularity for each direction.
/// </summary>
public sealed partial class StickPlot : UserControl
{
    private const double Side = 190, R = 70, C = Side / 2, MarkFrom = 81, MarkTo = 87, TrailSeconds = 0.35;
    private const double GoodError = 0.05, FairError = 0.12;

    private static readonly Windows.UI.Color
        Good = ColorHelper.FromArgb(255, 0x2E, 0xA8, 0x6B),
        Fair = ColorHelper.FromArgb(255, 0xE3, 0xA0, 0x2B),
        Bad = ColorHelper.FromArgb(255, 0xDE, 0x5B, 0x4B);

    private readonly SolidColorBrush _good = new(Good), _fair = new(Fair), _bad = new(Bad);
    private readonly Line[] _marks = new Line[CircularityMeter.Sectors];

    private readonly Path _edge = new()
    {
        Style = Ui.Style("PlotLine"),
        Opacity = 0.9,
        StrokeLineJoin = PenLineJoin.Round
    };

    private readonly Path _area = new() { Style = Ui.Style("PlotAccent"), Opacity = 0.12 };

    private readonly Trail _trail = new("PlotLine", 4, TrailSeconds) { Line = { Opacity = 0.35 } };

    private readonly Ellipse _halo = new() { Width = 28, Height = 28, Style = Ui.Style("PlotAccent"), Opacity = 0.18 };

    private readonly Ellipse _dot = new()
    {
        Width = 16,
        Height = 16,
        Style = Ui.Style("PlotAccent"),
        Stroke = new SolidColorBrush(Colors.White),
        StrokeThickness = 2.5
    };

    private readonly Ellipse _raw = new() { Width = 8, Height = 8, Style = Ui.Style("PlotMuted") };
    private readonly Ellipse _zone = new() { Style = Ui.Style("PlotAccent"), Opacity = 0 };
    private readonly Ellipse _deadzone = new() { Style = Ui.Style("PlotGrid"), StrokeDashArray = [3, 3] };

    // The target position of the stick, with three arrows pointing to it.
    private readonly Path _goal = new() { Style = Ui.Style("PlotAccent"), Opacity = 0.16 };
    private readonly Path _goalEdge = new()
    {
        Style = Ui.Style("PlotLine"),
        StrokeThickness = 1.5,
        Opacity = 0.7,
        StrokeLineJoin = PenLineJoin.Round
    };
    private readonly Polyline[] _arrows =
    [
        .. new[] { 0.35, 0.65, 1 }.Select(strength => new Polyline
        {
            Style = Ui.Style("PlotLine"),
            StrokeThickness = 3.5,
            Opacity = strength,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        })
    ];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _gateSum;
    private ((double, double) Position, (double, double)? Raw, double Deadzone)? _shown;

    public StickPlot()
    {
        var canvas = new Canvas { Width = Side, Height = Side };

        Ellipse Ring(double radius, string style, double opacity)
        {
            var e = new Ellipse
            {
                Width = 2 * R * radius,
                Height = 2 * R * radius,
                Style = Ui.Style(style),
                StrokeThickness = 1,
                Opacity = opacity
            };
            Center(e, 0, 0);
            return e;
        }

        canvas.Children.Add(Ring(1, "PlotDisk", 1));
        canvas.Children.Add(Ring(0.5, "PlotGrid", 0.25));
        canvas.Children.Add(new Line
        {
            X1 = C - R,
            X2 = C + R,
            Y1 = C,
            Y2 = C,
            Style = Ui.Style("PlotGrid"),
            Opacity = 0.25
        });
        canvas.Children.Add(new Line
        {
            Y1 = C - R,
            Y2 = C + R,
            X1 = C,
            X2 = C,
            Style = Ui.Style("PlotGrid"),
            Opacity = 0.25
        });

        for (var i = 0; i < _marks.Length; i++)
        {
            var from = At(i, MarkFrom / R);
            var to = At(i, MarkTo / R);
            _marks[i] = new Line
            {
                X1 = from.X,
                Y1 = from.Y,
                X2 = to.X,
                Y2 = to.Y,
                Style = Ui.Style("PlotGrid"),
                StrokeThickness = 3,
                Opacity = 0.22,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            canvas.Children.Add(_marks[i]);
        }

        Shape[] layers = [_area, _edge, _zone, _deadzone, _goal, _goalEdge, .. _arrows, _trail.Line, _raw, _halo, _dot];
        foreach (var e in layers)
        {
            canvas.Children.Add(e);
        }

        Content = canvas;
        Width = Height = Side;
    }

    /// <summary>Target position of the stick, or null.</summary>
    public StickGoal? Goal
    {
        get;
        set
        {
            if (value == field) return;

            field = value;
            // A geometry cannot be shared between shapes.
            _goal.Data = value is { } place ? Place(place) : null;
            _goalEdge.Data = value is { } same ? Place(same) : null;

            for (var i = 0; i < _arrows.Length; i++)
            {
                _arrows[i].Points = value?.Side is { } side ? Arrow(Math.Atan2(side.Y, side.X), 26 + 12 * i) : [];
            }
        }
    }

    private static Geometry Place(StickGoal goal)
    {
        var inside = goal.Radius * R;
        if (goal.Side is not { } side)
        {
            return new EllipseGeometry { Center = On(goal.Middle), RadiusX = inside, RadiusY = inside };
        }

        var to = goal.Outline(side.X, side.Y);
        var turn = side.X * side.Y > 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
        var back = side.X * side.Y > 0 ? SweepDirection.Counterclockwise : SweepDirection.Clockwise;

        return new PathGeometry
        {
            Figures =
            {
                new PathFigure
                {
                    StartPoint = On(to[0]),
                    IsClosed = true,
                    Segments =
                    {
                        new ArcSegment { Point = On(to[1]), Size = new Size(inside, inside), SweepDirection = turn },
                        new LineSegment { Point = On(to[2]) },
                        new ArcSegment { Point = On(to[3]), Size = new Size(R, R), SweepDirection = back }
                    }
                }
            }
        };
    }

    // Far: distance of its tip from the centre.
    private static PointCollection Arrow(double angle, double far)
    {
        const double head = 9, wide = Math.PI * 0.75;
        var tip = From(new Point(C, C), angle, far);

        return [From(tip, angle + wide, head), tip, From(tip, angle - wide, head)];

        static Point From(Point start, double turn, double length) =>
            new(start.X + Math.Cos(turn) * length, start.Y + Math.Sin(turn) * length);
    }

    /// <summary>Precise mode for the dead zone: smaller dot, filled zone.</summary>
    public bool IsPrecise
    {
        set
        {
            (_dot.Width, _dot.Height, _dot.StrokeThickness) = value ? (9, 9, 1.5) : (16, 16, 2.5);
            (_halo.Width, _halo.Height) = value ? (0, 0) : (28, 28);
            _zone.Opacity = value ? 0.16 : 0;
            _shown = null;
        }
    }

    public void Update(
        (double x, double y) position,
        (double x, double y)? raw = null,
        double deadzone = 0,
        CircularityMeter? gate = null)
    {
        if (_shown != (position, raw, deadzone))
        {
            _shown = (position, raw, deadzone);
            Center(_dot, position.x, position.y);
            Center(_halo, position.x, position.y);
            _raw.Opacity = raw == null ? 0 : 1;

            if (raw is { } r)
            {
                Center(_raw, r.x, r.y);
            }

            _zone.Width = _zone.Height = _deadzone.Width = _deadzone.Height = 2 * R * deadzone;
            Center(_zone, 0, 0);
            Center(_deadzone, 0, 0);
        }

        _trail.Add(new Point(C + position.x * R, C + position.y * R), _clock.Elapsed.TotalSeconds);

        var sum = gate?.MaxRadius.Sum() ?? 0;
        if (sum == _gateSum) return;

        _gateSum = sum;
        ShowEdge(gate == null ? new double[CircularityMeter.Sectors] : (double[])gate.MaxRadius.Clone());
    }

    private void ShowEdge(double[] radius)
    {
        var n = radius.Length;
        for (var i = 0; i < n; i++)
        {
            var error = Math.Abs(1 - radius[i]);
            if (radius[i] <= 0)
            {
                _marks[i].ClearValue(Shape.StrokeProperty);
            }
            else
            {
                _marks[i].Stroke = error < GoodError ? _good
                    : error < FairError ? _fair
                    : _bad;
            }

            _marks[i].Opacity = radius[i] <= 0 ? 0.22 : 1;
        }

        var edge = new PathGeometry();
        var complete = radius.All(r => r > 0);
        if (complete)
        {
            edge.Figures.Add(Curve(radius, 0, n));
            // A geometry cannot be shared between shapes.
            _area.Data = new PathGeometry { Figures = { Curve(radius, 0, n) } };
        }
        else
        {
            _area.Data = null;
            // Draw separate arcs, so that gaps are not connected.
            for (var i = 0; i < n; i++)
            {
                if (radius[i] <= 0 || radius[(i + n - 1) % n] > 0) continue;

                var length = 1;
                while (radius[(i + length) % n] > 0)
                {
                    length++;
                }

                if (length > 1)
                {
                    edge.Figures.Add(Curve(radius, i, length));
                }
            }
        }

        _edge.Data = edge;
    }

    // Smooth curve through the measured points (Catmull-Rom). All points = closed.
    private static PathFigure Curve(double[] radius, int start, int count)
    {
        var n = radius.Length;
        var closed = count == n;

        Point P(int i)
        {
            if (!closed)
            {
                i = Math.Clamp(i, 0, count - 1);
            }

            var k = (start + i + n) % n;
            return At(k, radius[k]);
        }

        var figure = new PathFigure { StartPoint = P(0), IsClosed = closed, IsFilled = closed };
        for (var i = 0; i < (closed ? count : count - 1); i++)
        {
            var a = P(i - 1);
            var b = P(i);
            var c = P(i + 1);
            var d = P(i + 2);
            figure.Segments.Add(new BezierSegment
            {
                Point1 = new Point(b.X + (c.X - a.X) / 6, b.Y + (c.Y - a.Y) / 6),
                Point2 = new Point(c.X - (d.X - b.X) / 6, c.Y - (d.Y - b.Y) / 6),
                Point3 = c,
            });
        }

        return figure;
    }

    private static Point At(int sector, double radius)
    {
        var a = sector * 2 * Math.PI / CircularityMeter.Sectors - Math.PI;
        return new Point(C + Math.Cos(a) * radius * R, C + Math.Sin(a) * radius * R);
    }

    private static Point On((double X, double Y) place) => new(C + place.X * R, C + place.Y * R);

    private static void Center(Ellipse e, double x, double y)
    {
        Canvas.SetLeft(e, C + x * R - e.Width / 2);
        Canvas.SetTop(e, C + y * R - e.Height / 2);
    }
}

/// <summary>Scrolling chart with up to three series.</summary>
public sealed partial class LineGraph : UserControl
{
    private const int Samples = 240;
    private const double H = 110;
    private readonly Canvas _canvas = new() { Height = H };
    private readonly Polyline[] _lines;
    private readonly Queue<double>[] _data;
    private readonly Line _zero = new() { Style = Ui.Style("PlotGrid"), Opacity = 0.5, Y1 = H / 2, Y2 = H / 2 };

    public static readonly Windows.UI.Color[] SeriesColors =
    [
        Colors.IndianRed, Colors.MediumSeaGreen, Colors.CornflowerBlue
    ];

    /// <summary>Maximum of the scale.</summary>
    public double Range { get; set; } = 1;

    public LineGraph()
    {
        var series = SeriesColors.Length;
        _canvas.Children.Add(_zero);
        _lines = new Polyline[series];
        _data = new Queue<double>[series];

        for (var i = 0; i < series; i++)
        {
            _data[i] = new Queue<double>();
            _lines[i] = new Polyline { Stroke = new SolidColorBrush(SeriesColors[i]), StrokeThickness = 1.5 };
            _canvas.Children.Add(_lines[i]);
        }

        Content = _canvas;
    }

    public void Push(params double[] values)
    {
        var w = ActualWidth;
        _zero.X2 = w;

        for (var i = 0; i < _lines.Length; i++)
        {
            _data[i].Enqueue(values[i]);
            if (_data[i].Count > Samples)
            {
                _data[i].Dequeue();
            }

            var points = new PointCollection();
            var n = 0;

            foreach (var v in _data[i])
            {
                points.Add(new Point(n++ * w / (Samples - 1), H / 2 - Math.Clamp(v / Range, -1, 1) * (H / 2 - 2)));
            }

            _lines[i].Points = points;
        }
    }
}
