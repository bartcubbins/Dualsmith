// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only


using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>
/// Trail of a stick or a touch. Updating the line for every frame of a fast monitor used 20% of a CPU core, so it is
/// only updated after moving a few pixels. The dot at its end hides this.
/// </summary>
/// <param name="style">Key of the line style.</param>
/// <param name="seconds">Lifetime of a point.</param>
internal sealed class Trail(string style, double thickness, double seconds)
{
    private const double Step = 4;

    // One per point.
    private readonly Queue<double> _times = new();
    private Point _last;

    public Polyline Line { get; } = new()
    {
        Style = Ui.Style(style),
        StrokeThickness = thickness,
        StrokeLineJoin = PenLineJoin.Round,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        Points = []
    };

    /// <param name="now">Current time in seconds.</param>
    public void Add(Point at, double now)
    {
        if (_times.Count == 0 || Math.Abs(at.X - _last.X) + Math.Abs(at.Y - _last.Y) >= Step)
        {
            Line.Points.Add(at);
            _times.Enqueue(now);
            _last = at;
        }

        // Keeps the last point as the start of the next movement.
        RemoveOld(now, 1);
    }

    /// <param name="keep">Minimum number of points to keep.</param>
    public void RemoveOld(double now, int keep = 0)
    {
        while (_times.Count > keep && now - _times.Peek() > seconds)
        {
            _times.Dequeue();
            Line.Points.RemoveAt(0);
        }
    }

    public void Clear()
    {
        _times.Clear();
        Line.Points.Clear();
    }
}
