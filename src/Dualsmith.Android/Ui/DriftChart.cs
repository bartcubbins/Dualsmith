// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Android.Graphics;
using Dualsmith.Core;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Distance of a stick from its centre, by day.</summary>
internal sealed class DriftChart() : LineChart(170)
{
    private StickCurve? _curve;

    public void Show(StickCurve curve)
    {
        _curve = curve;
        ContentDescription = $"{Loc.T(curve.Name)}. {curve.Text}";
        this.Visible(curve.Days.Length > 0);
        Invalidate();
    }

    protected override int Count => _curve?.Days.Length ?? 0;
    protected override double ScaleEnd => _curve!.Top;

    protected override Vector2 At(int index)
    {
        var days = _curve!.Days;
        var from = days[0].Day.DayNumber;
        var span = days[^1].Day.DayNumber - from;
        var x = span == 0 ? (From + To) / 2 : From + (To - From) * (days[index].Day.DayNumber - from) / span;
        return new Vector2(x, AtY(days[index].Value));
    }

    protected override string GetText(int index)
    {
        var (day, value) = _curve!.Days[index];
        return $"{day:dd.MM.yyyy}   {value:0.0}%";
    }

    protected override void DrawChart(Canvas canvas)
    {
        var curve = _curve!;
        DrawScale(canvas, 4, "%");
        if (curve.DeadZone > 0 && curve.DeadZone <= curve.Top)
        {
            DrawLimit(canvas, curve.DeadZone, "health.DeadZone");
        }

        DrawLine(canvas);
        DrawDot(canvas, Count - 1);

        var (first, last) = ($"{curve.Days[0].Day:dd.MM.yyyy}", $"{curve.Days[^1].Day:dd.MM.yyyy}");
        if (first == last)
        {
            DrawTime(canvas, last, At(0).X, 0.5f);
            return;
        }

        DrawTime(canvas, first, From, 0);
        DrawTime(canvas, last, To, 1);
    }
}
