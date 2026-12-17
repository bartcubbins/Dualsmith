// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

namespace Dualsmith.Core.DualSense;

/// <summary>
/// Collects button presses from the input thread for another thread. Ignores buttons that were already held, and
/// combinations with PS.
/// </summary>
public sealed class PressBuffer
{
    private Buttons _before = ~Buttons.None;
    private int _pressed;

    public void Feed(InputState s)
    {
        var fresh = s.Buttons & ~_before;
        _before = s.Buttons;

        if (fresh != 0 && !s.IsPressed(Buttons.PS))
        {
            Interlocked.Or(ref _pressed, (int)fresh);
        }
    }

    /// <summary>Buttons pressed since the last call.</summary>
    public Buttons Drain() => (Buttons)Interlocked.Exchange(ref _pressed, 0);
}
