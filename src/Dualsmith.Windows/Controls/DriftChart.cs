// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.ViewModels;
using Microsoft.UI.Xaml.Automation;
using Windows.Foundation;

namespace Dualsmith.Controls;

/// <summary>Distance of a stick from its centre at rest, by day.</summary>
public sealed partial class DriftChart() : LinePlot(170)
{
    private StickCurve? _curve;

    /// <summary>Hidden without data.</summary>
    public void Show(StickCurve curve)
    {
        _curve = curve;
        AutomationProperties.SetName(this, $"{Loc.T(curve.Name)}. {curve.Text}");
        Redraw();
    }

    protected override int Count => _curve?.Days.Length ?? 0;
    protected override double Top => _curve!.Top;

    protected override string GetText(int index) =>
        $"{_curve!.Days[index].Day:dd.MM.yyyy}   {_curve.Days[index].Value:0.0}%";

    protected override Point At(int index)
    {
        var days = _curve!.Days;
        var from = days[0].Day.DayNumber;
        var span = days[^1].Day.DayNumber - from;
        var part = span == 0 ? 0.5 : (days[index].Day.DayNumber - from) / (double)span;

        return new(LeftEdge + PlotWidth * part, Y(days[index].Value));
    }

    protected override void Draw()
    {
        var curve = _curve!;
        DrawScale(4, "%");

        if (curve.DeadZone > 0 && curve.DeadZone <= curve.Top)
        {
            DrawLimit(curve.DeadZone, "health.DeadZone");
        }

        DrawLine();
        DrawDot(Count - 1);

        var first = curve.Days[0].Day;
        var last = curve.Days[^1].Day;
        if (first == last)
        {
            DrawTime($"{last:dd.MM.yyyy}", At(0).X, 0.5);
            return;
        }

        DrawTime($"{first:dd.MM.yyyy}", LeftEdge, 0);
        DrawTime($"{last:dd.MM.yyyy}", ActualWidth - RightEdge, 1);
    }
}
