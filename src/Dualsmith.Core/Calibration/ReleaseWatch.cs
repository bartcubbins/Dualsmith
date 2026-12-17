// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.Calibration;

/// <summary>
/// Measures the resting offset after a stick is released. Worn sticks settle differently depending on the direction, so
/// all four are needed.
/// </summary>
public sealed class ReleaseWatch
{
    /// <summary>Same order as the bits of <see cref="Seen"/>.</summary>
    public static readonly string[] Sides = ["←", "→", "↑", "↓"];

    private const int AllSides = 0b1111;
    private const double Pushed = 0.5;
    // Beyond this the stick is still held.
    private const double Back = 0.4;
    // Above the noise of a worn stick, but below a slow return to the centre.
    private const double NoiseLimit = 0.06;
    private const int StillReports = 200;

    private (double X, double Y) _still;
    private int _side = -1, _reports;
    private double _farthest, _now;

    /// <summary>Bit mask of the directions the stick has returned from.</summary>
    public int Seen { get; private set; }

    /// <summary>Largest resting offset seen so far, 0..1.</summary>
    public double Farthest { get; private set; }

    /// <summary>The stick was pushed and has not settled yet.</summary>
    public bool IsAway => _side >= 0;

    public bool IsDone => Seen == AllSides;

    public string Left => string.Join(" ", Sides.Where((_, i) => (Seen & 1 << i) == 0));

    public void Reset()
    {
        _side = -1;
        _reports = 0;
        _farthest = 0;
        _now = 0;
        Seen = 0;
        Farthest = 0;
    }

    /// <param name="x">-1..1 after calibration, down is positive.</param>
    public void Feed(double x, double y)
    {
        var r = Math.Sqrt(x * x + y * y);
        if (r > Pushed)
        {
            if (_side < 0 || r > _farthest)
            {
                _side = Math.Abs(x) > Math.Abs(y) ? x < 0 ? 0 : 1
                    : y < 0 ? 2
                    : 3;
                _farthest = r;
            }

            _reports = 0;
            return;
        }

        if (_side < 0) return;

        if (r > Back || _reports == 0 || Math.Abs(x - _still.X) > NoiseLimit || Math.Abs(y - _still.Y) > NoiseLimit)
        {
            _still = (x, y);
            _reports = 0;
            _now = 0;
        }

        _now = Math.Max(_now, r);
        if (r > Back || ++_reports < StillReports) return;

        Farthest = Math.Max(Farthest, _now);
        Seen |= 1 << _side;
        _side = -1;
        _reports = 0;
        _farthest = 0;
    }
}
