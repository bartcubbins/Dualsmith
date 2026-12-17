// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Numerics;
using Android.Graphics;
using Dualsmith.Core;
using Dualsmith.ViewModels;

namespace Dualsmith.Droid;

/// <summary>Longest gaps between reports, with dots where reports were lost.</summary>
internal sealed class LinkChart : LineChart
{
    private LinkCurve? _curve;

    public LinkChart() : base(170) => ContentDescription = Loc.T("tester.LongestPause");

    /// <summary>Called for every new point.</summary>
    public void Show(LinkCurve curve)
    {
        if (_curve == curve) return;

        _curve = curve;
        Invalidate();
    }

    protected override int Count => _curve?.Points.Length ?? 0;
    protected override double ScaleEnd => _curve!.Top;
    protected override string GetText(int index) => _curve!.GetText(index);

    protected override Vector2 At(int index) =>
        new(From + (To - From) * (float)_curve!.Place(index), AtY(_curve.Points[index].LongestMs));

    protected override void DrawChart(Canvas canvas)
    {
        DrawScale(canvas, 2);
        DrawLimit(canvas, LinkCurve.UsualMs, "tester.UsualPause");
        DrawLine(canvas);

        foreach (var i in _curve!.Losses((To - From) / Ui.Dp(1)))
        {
            DrawDot(canvas, i, 4, Ui.Bad);
        }

        DrawTime(canvas, _curve.Oldest, From, 0);
        DrawTime(canvas, Loc.T("tester.Now"), To, 1);
    }
}
