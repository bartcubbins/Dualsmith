// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.Calibration;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.History;

/// <summary>
/// Records the resting position of the sticks each time the controller is put down, to show wear over time.
/// </summary>
public sealed class StickRestLog(PadHistory history, Action changed)
{
    private const double LooksAfter = 3, LooksFor = 1;
    private const int MaxDays = 400, MaxWeight = 20;

    // Beyond this deflection the stick is not at rest.
    private const double TooFar = 0.35;

    private readonly IdleWatch _idle = new();
    private double _lx, _ly, _rx, _ry;
    private int _count;
    private bool _done;

    public void Feed(InputState s, ImuCalibration? imu, DateOnly today)
    {
        _idle.Feed(s, imu);
        if (_idle.IdleSeconds < LooksAfter)
        {
            _lx = 0;
            _ly = 0;
            _rx = 0;
            _ry = 0;
            _count = 0;
            _done = false;

            return;
        }

        if (_done || !s.IsFullReport) return;

        var l = StickProcessor.Normalize(s.LeftX, s.LeftY);
        var r = StickProcessor.Normalize(s.RightX, s.RightY);
        _lx += l.x;
        _ly += l.y;
        _rx += r.x;
        _ry += r.y;
        _count++;
        if (_idle.IdleSeconds < LooksAfter + LooksFor) return;

        _done = true;
        Add(today, _lx / _count, _ly / _count, _rx / _count, _ry / _count);
    }

    private void Add(DateOnly today, double lx, double ly, double rx, double ry)
    {
        if (Math.Max(Math.Sqrt(lx * lx + ly * ly), Math.Sqrt(rx * rx + ry * ry)) > TooFar) return;

        var days = history.Sticks;
        var day = days.Count > 0 && days[^1].Day == today ? days[^1] : new StickDay(today, 0, 0, 0, 0, 0);
        double weight = Math.Min(day.Count, MaxWeight);

        double Mean(double old, double value) => Math.Round((old * weight + value) / (weight + 1), 5);

        day = new StickDay(
            today, day.Count + 1, Mean(day.LeftX, lx), Mean(day.LeftY, ly), Mean(day.RightX, rx), Mean(day.RightY, ry));
        history.Sticks = [.. days.Where(d => d.Day != today).TakeLast(MaxDays - 1), day];
        changed();
    }
}
