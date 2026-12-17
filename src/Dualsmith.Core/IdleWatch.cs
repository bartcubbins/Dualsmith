// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Dualsmith.Core.DualSense;

namespace Dualsmith.Core;

/// <summary>Detects an unused controller: no input and no movement.</summary>
public sealed class IdleWatch
{
    private const int StickMoved = 10, TriggerMoved = 10;
    private const double TurnedDps = 4;

    private byte _lx, _ly, _rx, _ry, _l2, _r2;
    private Buttons _buttons;
    // Slow average, the gyroscope is not exactly zero at rest.
    private double _gx, _gy, _gz;
    private double _used = double.NaN;

    public double IdleSeconds { get; private set; }

    public void Restart() => _used = double.NaN;

    public void Feed(InputState s, ImuCalibration? imu)
    {
        var now = s.ReceivedTicks / (double)Stopwatch.Frequency;
        var first = double.IsNaN(_used);
        var used = first
                       || s.Buttons != Buttons.None
                       || s.Buttons != _buttons
                       || s.Touch0.Active
                       || s.Touch1.Active
                       || Math.Abs(s.LeftX - _lx) > StickMoved
                       || Math.Abs(s.LeftY - _ly) > StickMoved
                       || Math.Abs(s.RightX - _rx) > StickMoved
                       || Math.Abs(s.RightY - _ry) > StickMoved
                       || Math.Abs(s.L2 - _l2) > TriggerMoved
                       || Math.Abs(s.R2 - _r2) > TriggerMoved;

        if (s.IsFullReport)
        {
            var (x, y, z) = imu?.GyroDps(s.GyroX, s.GyroY, s.GyroZ)
                ?? ImuCalibration.DefaultGyro(s.GyroX, s.GyroY, s.GyroZ);
            if (first)
            {
                _gx = x;
                _gy = y;
                _gz = z;
            }

            used |= Math.Abs(x - _gx) > TurnedDps || Math.Abs(y - _gy) > TurnedDps || Math.Abs(z - _gz) > TurnedDps;
            const double k = 0.01;
            _gx += (x - _gx) * k;
            _gy += (y - _gy) * k;
            _gz += (z - _gz) * k;
        }

        if (used)
        {
            // Only updated here, because stick drift does not count as use.
            _lx = s.LeftX;
            _ly = s.LeftY;
            _rx = s.RightX;
            _ry = s.RightY;
            _l2 = s.L2;
            _r2 = s.R2;
            _buttons = s.Buttons;
            _used = now;
        }

        IdleSeconds = now - _used;
    }
}
