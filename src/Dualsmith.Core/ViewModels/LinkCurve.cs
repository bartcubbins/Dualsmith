// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core;
using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

/// <summary>
/// Data of the connection chart: the longest gap between reports per point. The report rate would hide problems,
/// because late reports still arrive.
/// </summary>
/// <param name="PointMs">Time between two points.</param>
/// <param name="Seconds">Length of the chart, even if there are not enough points yet.</param>
public sealed record LinkCurve(LinkPoint[] Points, int PointMs, int Seconds)
{
    /// <summary>A good connection stays below this.</summary>
    public const double UsualMs = 30;

    private const double DotSize = 5;

    private static readonly double[] Tops = [50, 100, 200];

    /// <summary>Maximum of the scale in ms. Longer gaps are clipped.</summary>
    public double Top { get; } = Tops.FirstOrDefault(t => Points.All(p => p.LongestMs <= t), Tops[^1]);

    /// <summary>Label at the left end.</summary>
    public string Oldest =>
        Seconds < 60 ? Loc.F("tester.SecondsAgo", Seconds) : Loc.F("tester.MinutesAgo", Seconds / 60);

    /// <summary>Horizontal position of a point, 0 to 1. The newest is on the right.</summary>
    public double Place(int index) => 1 - (Points.Length - 1 - index) / (Seconds * 1000.0 / PointMs - 1);

    /// <summary>Points with lost reports, without overlapping ones.</summary>
    /// <param name="width">Width of the chart.</param>
    public IEnumerable<int> Losses(double width)
    {
        var last = double.NegativeInfinity;
        for (var i = 0; i < Points.Length; i++)
        {
            var x = Place(i) * width;
            if (Points[i].Lost == 0 || x - last < DotSize) continue;

            last = x;
            yield return i;
        }
    }

    public string GetText(int index)
    {
        var p = Points[index];
        var ago = (Points.Length - 1 - index) * PointMs / 1000.0;

        return p.Lost > 0
            ? Loc.F("tester.SecondWithLost", ago, p.LongestMs, p.Lost)
            : Loc.F("tester.SecondOfTheLink", ago, p.LongestMs);
    }
}
