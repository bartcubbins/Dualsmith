// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Calibration;

public enum CalibrationStep { Idle, Center, Range, Done }

/// <summary>
/// Two-step stick calibration wizard engine.
/// Step 1 (Centre): stick released, samples are averaged to find the rest position and noise.
/// Step 2 (Range): stick rotated along the gate, records min/max per axis and per-angle max radius.
/// Samples come from the input thread, steps from the UI thread.
/// </summary>
public sealed class StickCalibrator
{
    // Enough for minutes at 1000 reports per second. Further samples are ignored.
    private const int MaxCenterSamples = 5000, MaxRangeSamples = 200_000;

    // A sector counts as visited beyond half of the radius. Squared.
    private const double VisitedSquared = 0.5 * 0.5;

    // Sectors below this radius count as not visited.
    private const double MinRadius = 0.3;

    private readonly Lock _lock = new();
    private readonly List<(byte x, byte y)> _center = new();
    private readonly List<(byte x, byte y)> _range = new();

    public CalibrationStep Step { get; private set; } = CalibrationStep.Idle;
    public int CenterSamples => _center.Count;
    internal int RangeSamples => _range.Count;
    public StickCalibrationData Result { get; private set; } = new();

    /// <summary>Fraction (0..1) of angular sectors that have been visited near the edge.</summary>
    internal double RangeCoverage
    {
        get
        {
            using var hold = EnterLock();
            if (_range.Count == 0) return 0;

            var cx = Result.CenterX;
            var cy = Result.CenterY;
            var hit = new bool[StickCalibrationData.Sectors];

            foreach (var (x, y) in _range)
            {
                var dx = (x - cx) / StickProcessor.Half;
                var dy = (y - cy) / StickProcessor.Half;
                if (dx * dx + dy * dy > VisitedSquared)
                {
                    hit[StickProcessor.SectorIndex(dx, dy, hit.Length)] = true;
                }
            }

            return hit.Count(h => h) / (double)hit.Length;
        }
    }

    private Lock.Scope EnterLock() => _lock.EnterScope();

    public void StartCenter()
    {
        using var hold = EnterLock();
        _center.Clear();
        _range.Clear();
        Result = new StickCalibrationData();
        Step = CalibrationStep.Center;
    }

    public void StartRange()
    {
        using var hold = EnterLock();
        FinishCenter();
        _range.Clear();
        Step = CalibrationStep.Range;
    }

    public void Feed(byte x, byte y)
    {
        using var hold = EnterLock();
        switch (Step)
        {
            case CalibrationStep.Center:
                if (_center.Count < MaxCenterSamples)
                {
                    _center.Add((x, y));
                }

                break;
            case CalibrationStep.Range:
                if (_range.Count < MaxRangeSamples)
                {
                    _range.Add((x, y));
                }

                break;
        }
    }

    private void FinishCenter()
    {
        if (_center.Count == 0) return;

        var cx = _center.Average(p => p.x);
        var cy = _center.Average(p => p.y);

        // Maximum distance from the average.
        var noise = _center.Max(p => Math.Sqrt(Math.Pow(p.x - cx, 2) + Math.Pow(p.y - cy, 2)));
        Result.CenterX = cx;
        Result.CenterY = cy;
        Result.RestNoise = noise / StickProcessor.Half;
    }

    public StickCalibrationData Finish()
    {
        using var hold = EnterLock();
        var r = Result;

        if (_range.Count > 0)
        {
            r.MinX = _range.Min(p => p.x);
            r.MaxX = _range.Max(p => p.x);
            r.MinY = _range.Min(p => p.y);
            r.MaxY = _range.Max(p => p.y);

            var centered = new double[StickCalibrationData.Sectors];
            var linear = new double[StickCalibrationData.Sectors];

            foreach (var (x, y) in _range)
            {
                // The edge is stored twice: unmodified and after scaling each axis (for the hybrid algorithm).
                var dx = (x - r.CenterX) / StickProcessor.Half;
                var dy = (y - r.CenterY) / StickProcessor.Half;
                var i = StickProcessor.SectorIndex(dx, dy, centered.Length);
                centered[i] = Math.Max(centered[i], Math.Sqrt(dx * dx + dy * dy));

                var (lx, ly) = StickProcessor.LinearAxis(x, y, r);
                var j = StickProcessor.SectorIndex(lx, ly, linear.Length);
                linear[j] = Math.Max(linear[j], Math.Sqrt(lx * lx + ly * ly));
            }

            r.RadialCentered = FillGaps(centered);
            r.RadialLinear = FillGaps(linear);
        }

        r.IsCalibrated = true;
        r.CalibratedAt = DateTime.Now;
        Step = CalibrationStep.Done;

        return r;
    }

    // Interpolates sectors that were not visited from their neighbours, or uses 1.0.
    private static double[] FillGaps(double[] s)
    {
        var n = s.Length;
        var o = (double[])s.Clone();
        if (s.All(v => v < MinRadius)) return Enumerable.Repeat(1.0, n).ToArray();

        for (var i = 0; i < n; i++)
        {
            if (o[i] >= MinRadius) continue;

            // Nearest measured sectors in both directions, with wrap-around.
            var back = 1;
            while (s[(i - back + n) % n] < MinRadius)
            {
                back++;
            }

            var ahead = 1;
            while (s[(i + ahead) % n] < MinRadius)
            {
                ahead++;
            }

            var before = s[(i - back + n) % n];
            var after = s[(i + ahead) % n];
            o[i] = before + (after - before) * back / (back + ahead);
        }

        return o;
    }

    public void Cancel()
    {
        using var hold = EnterLock();
        Step = CalibrationStep.Idle;
        _center.Clear();
        _range.Clear();
    }
}

/// <summary>
/// Measures how round the stick's outer gate is (like web gamepad testers):
/// records max radius per sector, average error = mean |1 - r| over visited sectors.
/// </summary>
public sealed class CircularityMeter
{
    public const int Sectors = 72;
    public readonly double[] MaxRadius = new double[Sectors];

    public void Reset() => Array.Clear(MaxRadius);

    public void Feed(double x, double y)
    {
        // Moving towards the edge.
        var r = Math.Sqrt(x * x + y * y);
        if (r < 0.5) return;

        var i = StickProcessor.SectorIndex(x, y, Sectors);
        if (r > MaxRadius[i])
        {
            MaxRadius[i] = r;
        }
    }

    public int Visited => MaxRadius.Count(r => r > 0);

    public double AverageErrorPercent
    {
        get
        {
            var v = MaxRadius.Where(r => r > 0).ToArray();
            return v.Length == 0 ? 0 : v.Average(r => Math.Abs(1 - r)) * 100;
        }
    }
}
