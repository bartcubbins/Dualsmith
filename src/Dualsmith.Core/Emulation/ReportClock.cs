// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core.Emulation;

/// <summary>
/// Time between two reports, based on the controller's own timestamps, as Bluetooth delivers reports unevenly.
/// </summary>
public struct ReportClock
{
    private uint _sensor;
    private long _ticks;

    public double Next(InputState s)
    {
        var sensor = unchecked(s.SensorTimestamp - _sensor) / 3_000_000.0;
        var clock = _ticks == 0 ? 0.004 : (s.ReceivedTicks - _ticks) / (double)Stopwatch.Frequency;
        _sensor = s.SensorTimestamp;
        _ticks = s.ReceivedTicks;

        return sensor is > 0 and < 0.1 ? sensor : Math.Clamp(clock, 0.0005, 0.05);
    }
}
