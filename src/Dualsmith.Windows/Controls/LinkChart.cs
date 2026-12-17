// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.ViewModels;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>Longest gaps between reports, with dots where reports were lost.</summary>
public sealed partial class LinkChart() : LinePlot(150)
{
    private LinkCurve? _curve;

    /// <summary>Set for every new point.</summary>
    public LinkCurve? Curve
    {
        get => _curve;
        set
        {
            _curve = value;
            Redraw();
        }
    }

    protected override int Count => _curve?.Points.Length ?? 0;
    protected override double Top => _curve!.Top;
    protected override string GetText(int index) => _curve!.GetText(index);

    protected override Point At(int index) =>
        new(LeftEdge + PlotWidth * _curve!.Place(index), Y(_curve.Points[index].LongestMs));

    protected override void Draw()
    {
        DrawScale(2);
        DrawLimit(LinkCurve.UsualMs, "tester.UsualPause");
        DrawLine();

        foreach (var i in _curve!.Losses(PlotWidth))
        {
            DrawDot(i, 8, "PlotBad");
        }

        DrawTime(_curve.Oldest, LeftEdge, 0);
        DrawTime("tester.Now", ActualWidth - RightEdge, 1);
    }
}
