// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>Line chart over time. Hovering shows the nearest value.</summary>
public abstract partial class LinePlot : UserControl
{
    protected const double LeftEdge = 40, RightEdge = 12, TopEdge = 10, BottomEdge = 24;

    private readonly double _height;

    // Transparent, so that it receives pointer events everywhere.
    private readonly Canvas _canvas = new() { Background = new SolidColorBrush(Colors.Transparent) };

    private readonly Line _cross;
    private readonly Ellipse _dot = Dot(10);
    private readonly TextBlock _hint = SmallText("");
    private readonly Border _bubble;
    // Horizontal position.
    private double? _pointer;

    protected LinePlot(double height)
    {
        _canvas.Height = _height = height;
        _cross = new Line { Style = Ui.Style("PlotGrid"), Y1 = TopEdge, Y2 = height - BottomEdge };
        _bubble = new Border
        {
            Style = Ui.Style("CardStyle"),
            Padding = new Thickness(8, 4, 8, 4),
            Child = _hint,
            IsHitTestVisible = false
        };
        Content = _canvas;
        SizeChanged += (_, _) => Redraw();
        _canvas.PointerMoved += (_, e) => PointAt(e.GetCurrentPoint(_canvas).Position.X);
        _canvas.PointerExited += (_, _) => PointAt(null);
    }

    protected abstract int Count { get; }

    /// <summary>Maximum of the scale.</summary>
    protected abstract double Top { get; }

    protected abstract Point At(int index);

    /// <summary>Tooltip text.</summary>
    protected abstract string GetText(int index);

    /// <summary>Draws the data using the methods below. Not called without data or space.</summary>
    protected abstract void Draw();

    protected void Redraw()
    {
        _canvas.Children.Clear();
        if (Count == 0 || ActualWidth < 120) return;

        Draw();
        _canvas.Children.Add(_cross);
        _canvas.Children.Add(_dot);
        _canvas.Children.Add(_bubble);
        PointAt(_pointer);
    }

    protected double PlotWidth => ActualWidth - LeftEdge - RightEdge;

    protected double Y(double value) =>
        _height - BottomEdge - Math.Clamp(value / Top, 0, 1) * (_height - TopEdge - BottomEdge);

    /// <param name="unit">Unit shown after the numbers.</param>
    protected void DrawScale(int parts, string unit = "")
    {
        for (var i = 0; i <= parts; i++)
        {
            var value = Top * i / parts;
            DrawLevel(value).Opacity = i == 0 ? 0.45 : 0.15;
            PlaceAt(SmallText($"{value:0.#}{unit}"), 0, Y(value) - 8);
        }
    }

    /// <summary>Draws a labelled dashed line.</summary>
    protected void DrawLimit(double value, string name)
    {
        var line = DrawLevel(value);
        line.Opacity = 0.7;
        line.StrokeDashArray = [4, 4];
        PlaceAt(SmallText(name), LeftEdge + 6, Y(value) - 17);
    }

    private Line DrawLevel(double value)
    {
        var line = new Line
        {
            X1 = LeftEdge,
            X2 = ActualWidth - RightEdge,
            Y1 = Y(value),
            Y2 = Y(value),
            Style = Ui.Style("PlotGrid")
        };
        _canvas.Children.Add(line);
        return line;
    }

    protected void DrawLine()
    {
        var points = new PointCollection();
        for (var i = 0; i < Count; i++)
        {
            points.Add(At(i));
        }

        _canvas.Children.Add(new Polyline
        {
            Points = points,
            Style = Ui.Style("PlotLine"),
            Opacity = 1,
            StrokeLineJoin = PenLineJoin.Round,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round
        });
    }

    protected void DrawDot(int index, double size = 10, string style = "PlotAccent")
    {
        var dot = Dot(size, style);
        Move(dot, At(index));
        _canvas.Children.Add(dot);
    }

    /// <summary>Draws a label below the axis.</summary>
    /// <param name="side">Horizontal alignment: 0 = x is the left edge of the text, 1 = the right edge.</param>
    protected void DrawTime(string text, double x, double side)
    {
        var t = SmallText(text);
        t.Measure(new Size(200, 40));
        PlaceAt(t, x - t.DesiredSize.Width * side, _height - 18);
    }

    private static TextBlock SmallText(string text)
    {
        var t = Ui.Note(text);
        t.FontSize = 11;
        t.TextWrapping = TextWrapping.NoWrap;

        return t;
    }

    private static Ellipse Dot(double size, string style = "PlotAccent") => new()
    {
        Width = size,
        Height = size,
        Style = Ui.Style(style),
        Stroke = new SolidColorBrush(Colors.White),
        StrokeThickness = size > 8 ? 2 : 1
    };

    private void PlaceAt(TextBlock text, double x, double y)
    {
        Canvas.SetLeft(text, x);
        Canvas.SetTop(text, y);
        _canvas.Children.Add(text);
    }

    private static void Move(Ellipse e, Point at)
    {
        Canvas.SetLeft(e, at.X - e.Width / 2);
        Canvas.SetTop(e, at.Y - e.Height / 2);
    }

    private void PointAt(double? x)
    {
        _pointer = x;
        var isShown = x != null && Count > 0;
        _cross.Visibility = _dot.Visibility = _bubble.Visibility =
            isShown ? Visibility.Visible : Visibility.Collapsed;
        if (!isShown) return;

        var nearest = Enumerable.Range(0, Count).MinBy(i => Math.Abs(At(i).X - x!.Value));
        var at = At(nearest);
        _cross.X1 = at.X;
        _cross.X2 = at.X;
        Move(_dot, at);
        _hint.Text = GetText(nearest);
        _bubble.Measure(new Size(300, 60));

        var w = _bubble.DesiredSize.Width;
        Canvas.SetLeft(_bubble, at.X + 10 + w > ActualWidth ? at.X - 10 - w : at.X + 10);
        Canvas.SetTop(
            _bubble, at.Y > _height / 2 ? TopEdge : _height - BottomEdge - _bubble.DesiredSize.Height - 4);
    }
}
