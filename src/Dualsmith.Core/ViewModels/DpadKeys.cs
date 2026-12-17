// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using Dualsmith.Core.DualSense;

namespace Dualsmith.ViewModels;

/// <summary>D-pad input with auto-repeat that speeds up over time. A single press is a single small step.</summary>
public sealed class DpadKeys
{
    // Seconds.
    private const double Waits = 0.4, Repeats = 0.05, FasterAfter = 1.2;
    // Steps at once.
    private const int Faster = 5;
    private const Buttons Directions = Buttons.DPadLeft | Buttons.DPadRight | Buttons.DPadUp | Buttons.DPadDown;

    private Buttons _held;
    private double _since, _next;

    /// <summary>Ignores buttons that are already held.</summary>
    public void Start() => _held = Directions | Buttons.L1 | Buttons.R1;

    /// <param name="time">Current time in seconds.</param>
    /// <returns>Buttons just pressed or repeated, and the number of steps.</returns>
    public (Buttons Fresh, int Right, int Down) GetSteps(Buttons held, double time)
    {
        var fresh = held & ~_held;
        var hasChanged = (held & Directions) != (_held & Directions);
        _held = held;

        if (hasChanged)
        {
            _since = time;
            _next = time + Waits;
            return Repeat(fresh, 1);
        }

        if ((held & Directions) == 0 || time < _next) return (fresh, 0, 0);

        _next = time + Repeats;
        return Repeat(held, time - _since < FasterAfter ? 1 : Faster);

        (Buttons, int, int) Repeat(Buttons to, int steps)
        {
            int Has(Buttons b) => (to & b) != 0 ? steps : 0;

            return (fresh, Has(Buttons.DPadRight) - Has(Buttons.DPadLeft), Has(Buttons.DPadDown) - Has(Buttons.DPadUp));
        }
    }
}
