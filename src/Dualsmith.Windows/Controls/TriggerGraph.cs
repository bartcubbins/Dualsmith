// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>
/// Force of a trigger effect: travel of the trigger on the x axis, resistance on the y axis. A line marks how far the
/// trigger is pressed.
/// </summary>
public sealed partial class TriggerGraph : UserControl
{
    private const double H = 96, Edge = 10;
    private const int Zones = 10;

    private readonly Rectangle _back = new()
    {
        Height = H,
        RadiusX = 8,
        RadiusY = 8,
        Style = Ui.Style("PlotDisk"),
        StrokeThickness = 0
    };

    private readonly Line[] _grid = [.. Enumerable.Range(0, Zones + 1).Select(_ => CreateLine("PlotGrid", 0.14))];
    private readonly Line _axis = CreateLine("PlotGrid", 0.5);
    private readonly Polygon _area = new() { Style = Ui.Style("PlotAccent"), Opacity = 0.14 };
    private readonly RectangleGeometry _pressedPart = new();
    private readonly Polygon _pressedArea;
    private readonly Line _press = CreateLine("PlotLine", 1);

    private readonly Polyline _line = new()
    {
        Style = Ui.Style("PlotLine"),
        Opacity = 1,
        StrokeLineJoin = PenLineJoin.Round
    };

    private (double Travel, double Force)[] _shape = [];
    private double _pressed;

    public TriggerGraph()
    {
        _pressedArea = new Polygon { Style = Ui.Style("PlotAccent"), Opacity = 0.35, Clip = _pressedPart };
        UIElement[] layers = [_back, .. _grid, _axis, _area, _pressedArea, _line, _press];
        var canvas = new Canvas { Height = H };
        foreach (var layer in layers)
        {
            canvas.Children.Add(layer);
        }

        Content = canvas;
        IsTabStop = false;
        SizeChanged += (_, _) => Redraw();
    }

    private static Line CreateLine(string style, double opacity) => new() { Style = Ui.Style(style), Opacity = opacity };

    /// <param name="shape">Travel and force from left to right, both 0..1.</param>
    public void Show((double Travel, double Force)[] shape)
    {
        _shape = shape;
        Redraw();
    }

    /// <param name="pressed">How far the trigger is pressed, 0..1.</param>
    public void Update(double pressed)
    {
        if (pressed == _pressed) return;

        _pressed = pressed;
        ShowPress();
    }

    private Point At(double x, double y) => new(Edge + x * (ActualWidth - 2 * Edge), H - Edge - y * (H - 2 * Edge));

    private void Redraw()
    {
        if (ActualWidth <= 2 * Edge) return;

        _back.Width = ActualWidth;
        Place(_axis, At(0, 0), At(1, 0));
        for (var i = 0; i < _grid.Length; i++)
        {
            Place(_grid[i], At(i / (double)Zones, 0), At(i / (double)Zones, 1));
        }

        // Shapes cannot share their points.
        _line.Points = CreatePoints();
        _area.Points = CreatePoints();
        _pressedArea.Points = CreatePoints();
        ShowPress();
    }

    private PointCollection CreatePoints()
    {
        var points = new PointCollection();
        foreach (var (travel, force) in _shape)
        {
            points.Add(At(travel, force));
        }

        return points;
    }

    private void ShowPress()
    {
        if (ActualWidth <= 2 * Edge) return;

        var top = At(_pressed, 1);
        _pressedPart.Rect = new Rect(0, 0, top.X, H);
        Place(_press, At(_pressed, 0), top);
        _press.Visibility = _pressed > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void Place(Line line, Point from, Point to) =>
        (line.X1, line.Y1, line.X2, line.Y2) = (from.X, from.Y, to.X, to.Y);
}
