// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Microsoft.UI;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>Simulated aim controlled by the gyroscope, together with the drift that calibration removes.</summary>
public sealed partial class AimField : UserControl
{
    private const double H = 300, PerDegree = 10, Step = 5 * PerDegree, Edge = 12;

    private readonly Canvas _canvas = new() { Height = H };
    private readonly Canvas _grid = new();

    private readonly Rectangle _back = new()
    {
        Style = Ui.Style("PlotDisk"),
        StrokeThickness = 1,
        Height = H,
        RadiusX = 8,
        RadiusY = 8
    };

    private readonly Line _way = new()
    {
        Style = Ui.Style("PlotGrid"),
        StrokeThickness = 1.5,
        StrokeDashArray = [3, 3],
        Opacity = 0.7
    };

    private readonly Ellipse _raw = new() { Width = 12, Height = 12, Style = Ui.Style("PlotMuted") };
    private readonly Ellipse _halo = new() { Width = 32, Height = 32, Style = Ui.Style("PlotAccent"), Opacity = 0.18 };

    private readonly Ellipse _dot = new()
    {
        Width = 16,
        Height = 16,
        Style = Ui.Style("PlotAccent"),
        Stroke = new SolidColorBrush(Colors.White),
        StrokeThickness = 2.5
    };

    private Vector2 _lastRaw, _last;

    public AimField()
    {
        IsTabStop = false;
        foreach (var e in new Microsoft.UI.Xaml.UIElement[] { _back, _grid, _way, _raw, _halo, _dot })
        {
            _canvas.Children.Add(e);
        }

        Content = _canvas;
        SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width != e.PreviousSize.Width)
            {
                DrawGrid();
            }

            Draw();
        };
    }

    /// <summary>In degrees right and down.</summary>
    public void Update(Vector2 raw, Vector2 corrected)
    {
        if (raw == _lastRaw && corrected == _last) return;

        _lastRaw = raw;
        _last = corrected;
        Draw();
    }

    private void DrawGrid()
    {
        var w = ActualWidth;
        _back.Width = w;
        _grid.Children.Clear();

        void Add(double x1, double y1, double x2, double y2, bool middle) =>
            _grid.Children.Add(new Line
            {
                X1 = x1,
                Y1 = y1,
                X2 = x2,
                Y2 = y2,
                Style = Ui.Style("PlotGrid"),
                Opacity = middle ? 0.45 : 0.14
            });

        for (var d = 0.0; d < w / 2; d += Step)
        {
            Add(w / 2 + d, 1, w / 2 + d, H - 1, d == 0);
            if (d > 0)
            {
                Add(w / 2 - d, 1, w / 2 - d, H - 1, false);
            }
        }

        for (var d = 0.0; d < H / 2; d += Step)
        {
            Add(1, H / 2 + d, w - 1, H / 2 + d, d == 0);
            if (d > 0)
            {
                Add(1, H / 2 - d, w - 1, H / 2 - d, false);
            }
        }
    }

    private void Draw()
    {
        var w = ActualWidth;
        if (w < 4 * Edge) return;

        Point At(Vector2 v) =>
            new(
                Math.Clamp(w / 2 + v.X * PerDegree, Edge, w - Edge),
                Math.Clamp(H / 2 + v.Y * PerDegree, Edge, H - Edge));

        static void PlaceAt(Ellipse e, Point p)
        {
            Canvas.SetLeft(e, p.X - e.Width / 2);
            Canvas.SetTop(e, p.Y - e.Height / 2);
        }

        var raw = At(_lastRaw);
        var dot = At(_last);
        PlaceAt(_raw, raw);
        PlaceAt(_halo, dot);
        PlaceAt(_dot, dot);
        _way.X1 = dot.X;
        _way.Y1 = dot.Y;
        _way.X2 = raw.X;
        _way.Y2 = raw.Y;
    }
}
