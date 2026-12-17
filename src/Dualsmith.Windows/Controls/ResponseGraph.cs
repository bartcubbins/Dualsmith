// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>
/// Response curve: input on the x axis, value received by games on the y axis. The dot marks the current input.
/// </summary>
public sealed partial class ResponseGraph : UserControl
{
    private const double W = 320, H = 170, Edge = 14, Dot = 14;
    private const int Steps = 160;

    private readonly Polyline _line = new()
    {
        Style = Ui.Style("PlotLine"),
        StrokeThickness = 3,
        Opacity = 1,
        StrokeLineJoin = PenLineJoin.Round,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round
    };

    private readonly Ellipse _dot = new()
    {
        Width = Dot,
        Height = Dot,
        Style = Ui.Style("PlotAccent"),
        Stroke = new SolidColorBrush(Colors.White),
        StrokeThickness = 2.5
    };

    private Func<double, double> _response = x => x;
    private double _at = -1;

    public ResponseGraph()
    {
        var canvas = new Canvas { Width = W, Height = H };
        canvas.Children.Add(new Rectangle
        {
            Width = W,
            Height = H,
            RadiusX = 8,
            RadiusY = 8,
            Style = Ui.Style("PlotDisk"),
            StrokeThickness = 0
        });

        for (var i = 0; i <= 4; i++)
        {
            var from = At(i / 4.0, 0);
            var to = At(i / 4.0, 1);
            canvas.Children.Add(Grid(from, to, i == 0));
            from = At(0, i / 4.0);
            to = At(1, i / 4.0);
            canvas.Children.Add(Grid(from, to, i == 0));
        }

        canvas.Children.Add(_line);
        canvas.Children.Add(_dot);
        Content = new Viewbox { Child = canvas, MaxWidth = 380, HorizontalAlignment = HorizontalAlignment.Left };
        IsTabStop = false;
        Redraw();
    }

    private static Line Grid(Point from, Point to, bool axis) =>
        new()
        {
            X1 = from.X,
            Y1 = from.Y,
            X2 = to.X,
            Y2 = to.Y,
            Style = Ui.Style("PlotGrid"),
            Opacity = axis ? 0.5 : 0.14
        };

    private static Point At(double x, double y) => new(Edge + x * (W - 2 * Edge), H - Edge - y * (H - 2 * Edge));

    /// <param name="response">Maps 0..1 to 0..1.</param>
    public void Show(Func<double, double> response)
    {
        _response = response;
        Redraw();
    }

    /// <summary>Call after the settings have changed.</summary>
    public void Redraw()
    {
        var points = new PointCollection();
        for (var i = 0; i <= Steps; i++)
        {
            points.Add(At(i / (double)Steps, _response(i / (double)Steps)));
        }

        _line.Points = points;
        var at = Math.Max(_at, 0);
        _at = -1;
        Update(at);
    }

    /// <param name="tilt">Current input, 0..1.</param>
    public void Update(double tilt)
    {
        if (tilt == _at) return;

        _at = tilt;
        var p = At(tilt, _response(tilt));
        Canvas.SetLeft(_dot, p.X - Dot / 2);
        Canvas.SetTop(_dot, p.Y - Dot / 2);
    }
}
