// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Calibration;

/// <summary>Detects drift: a stick that is not touched but does not rest in the centre.</summary>
/// <param name="stillSeconds">Time the stick has to stay still.</param>
public sealed class StickRest(double stillSeconds = 5)
{
    private const double Still = 0.03, Off = 0.06, Held = 0.3;
    private double _x, _y, _since = double.NaN;

    /// <summary>Not updated while the stick is in use.</summary>
    public bool IsOff { get; private set; }

    /// <summary>Last distance from the centre while the stick was untouched, null if not known yet.</summary>
    public double? Distance { get; private set; }

    /// <param name="x">Position after calibration, -1..1.</param>
    /// <param name="time">Current time in seconds.</param>
    public void Step(double x, double y, double time)
    {
        if (double.IsNaN(_since) || Math.Abs(x - _x) > Still || Math.Abs(y - _y) > Still)
        {
            _x = x;
            _y = y;
            _since = time;

            return;
        }

        var radius = Math.Sqrt(x * x + y * y);
        if (time - _since < stillSeconds || radius >= Held) return;

        IsOff = radius > Off;
        Distance = radius;
    }
}
